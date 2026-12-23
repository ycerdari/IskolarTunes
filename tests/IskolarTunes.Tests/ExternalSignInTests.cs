using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using IskolarTunes.Data;
using IskolarTunes.Models;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IskolarTunes.Tests;

// The real handlers issue the challenge and process state, cookies and callbacks.
// Only provider responses are simulated. The host has its own loopback test DB.
public class ExternalSignInTests
{
    private const string Login = "/Identity/Account/Login";
    private const string Manage = "/Identity/Account/Manage/ExternalLogins";
    private const string Email = "listener@example.invalid";
    private const string Destination = "/Library?filter=playlists&sort=recent";

    private sealed class Provider(bool verified) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            object data = request.RequestUri!.AbsolutePath switch
            {
                "/token" or "/login/oauth/access_token" => new { access_token = "test-only", token_type = "Bearer" },
                "/user" => new { id = 4321, name = "Test Listener" },
                "/user/emails" => new[]
                {
                    new { email = "other@example.invalid", verified = false, primary = true },
                    new { email = Email, verified, primary = false }
                },
                "/oauth2/v2/userinfo" or "/oauth2/v3/userinfo" or "/userinfo" =>
                    new { id = "g1", sub = "g1", name = "Test Listener", email = Email, verified_email = true },
                _ => throw new InvalidOperationException("Unexpected provider endpoint")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(data) });
        }
    }

    private static async Task WithSite(Func<HttpClient, ApplicationDbContext, Task> check, bool verified = true)
    {
        await DedicationSqlMigrationTests.WithFreshDatabaseAsync(async db =>
        {
            var connection = db.Database.GetConnectionString();
            await db.Database.MigrateAsync();
            await using var factory = new WebApplicationFactory<ApplicationDbContext>().WithWebHostBuilder(host =>
            {
                host.UseEnvironment("Testing")
                    .UseSetting("ConnectionStrings:DefaultConnection", connection)
                    .UseSetting("App:AdminEmail", "")
                    .UseSetting("Smtp:Host", "");
                foreach (var provider in new[] { "Google", "GitHub" })
                {
                    host.UseSetting($"Authentication:{provider}:ClientId", "test-only");
                    host.UseSetting($"Authentication:{provider}:ClientSecret", "test-only");
                }
                host.ConfigureServices(services =>
                {
                    services.PostConfigure<GoogleOptions>("Google", o => o.Backchannel = new HttpClient(new Provider(verified)));
                    services.PostConfigure<OAuthOptions>("GitHub", o => o.Backchannel = new HttpClient(new Provider(verified)));
                });
            });
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
            });
            await check(client, db);
        });
    }

    private static string Redirect(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.OriginalString;
    }

    private static async Task<HttpResponseMessage> Post(HttpClient client, string url, string html,
        string field, string value, string? password = null)
    {
        var token = Regex.Match(html, """name="__RequestVerificationToken"[^>]*value="([^"]+)""");
        Assert.True(token.Success, "Expected an antiforgery token");
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value), [field] = value
        };
        if (password != null) fields["Input.Password"] = password;
        return await client.PostAsync(url, new FormUrlEncodedContent(fields));
    }

    private static async Task<HttpResponseMessage> Authorize(HttpClient client, string page, string provider,
        bool link = false, bool cancel = false)
    {
        var html = await client.GetStringAsync(page);
        var form = link ? "link-login-form" : "external-account";
        var action = Regex.Match(html, $"<form id=\"{form}\"[^>]*action=\"([^\"]+)\"");
        Assert.True(action.Success, $"Missing {form}");
        var location = Redirect(await Post(client, WebUtility.HtmlDecode(action.Groups[1].Value), html, "provider", provider));
        var challenge = new Uri(location);
        Assert.Equal(provider == "Google" ? "accounts.google.com" : "github.com", challenge.Host);
        var query = QueryHelpers.ParseQuery(challenge.Query);
        if (provider == "Google") Assert.Equal("select_account", query["prompt"].ToString());
        else Assert.False(query.ContainsKey("prompt"));
        var callback = query["redirect_uri"].ToString();
        Assert.Equal("https://localhost/signin-" + provider.ToLowerInvariant(), callback);
        var result = QueryHelpers.AddQueryString(callback, "state", query["state"].ToString());
        var response = await client.GetAsync(result + (cancel ? "&error=access_denied" : "&code=test-only"));
        return await client.GetAsync(Redirect(response));
    }

    [DedicationSqlFact]
    public Task NewGitHubListenerConfirmsOnceThenSignsInDirectly() => WithSite(async (client, db) =>
    {
        var start = QueryHelpers.AddQueryString(Login, "returnUrl", Destination);
        var confirm = await Authorize(client, start, "GitHub");
        var html = await confirm.Content.ReadAsStringAsync();
        Assert.Equal("Finish signing up with GitHub", Regex.Match(html, "<h1[^>]*>([^<]*)</h1>").Groups[1].Value.Trim());
        var action = Regex.Match(html, """<form[^>]*action="([^"]*handler=Confirmation[^"]*)""", RegexOptions.IgnoreCase);
        Assert.True(action.Success);
        var created = await Post(client, WebUtility.HtmlDecode(action.Groups[1].Value), html, "Input.Email", Email);
        Assert.Equal(Destination, Redirect(created));
        var user = await db.Users.SingleAsync(u => u.Email == Email);
        Assert.True(user.EmailConfirmed);
        Assert.Equal(user.Id, (await db.UserLogins.SingleAsync()).UserId);
        var manage = await client.GetStringAsync(Manage);
        Assert.Contains(">GitHub</strong>", manage);
        Assert.DoesNotContain("remove-login-GitHub", manage);
        var expired = Redirect(await client.GetAsync(Manage + "?handler=LinkLoginCallback"));
        Assert.Contains("unchanged", await client.GetStringAsync(expired));
        var cancel = Redirect(await Authorize(client, Manage, "Google", link: true, cancel: true));
        Assert.StartsWith(Manage, cancel);
        Assert.Single(await db.UserLogins.ToListAsync());
        await SignOut(client);
        Assert.Equal(Destination, Redirect(await Authorize(client, start, "GitHub")));
        Assert.Single(await db.Users.ToListAsync());
    });

    [DedicationSqlFact]
    public Task UnverifiedGitHubEmailDoesNotCreateAnAccount() => WithSite(async (client, db) =>
    {
        var retry = Redirect(await Authorize(client, Login, "GitHub"));
        Assert.StartsWith(Login, retry);
        Assert.Contains("Verify an email in GitHub", await client.GetStringAsync(retry));
        Assert.Empty(await db.Users.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.UserLogins.ToListAsync());
    }, verified: false);

    private static async Task SignOut(HttpClient client)
    {
        var html = await client.GetStringAsync(Manage);
        Redirect(await Post(client, "/Identity/Account/Logout", html, "returnUrl", "/"));
        Redirect(await client.GetAsync("/Library"));
    }

    [DedicationSqlFact]
    public Task ExistingPasswordAccountCanRetryThenConnectGitHub() => WithSite(async (client, db) =>
    {
        var user = new ApplicationUser
        {
            UserName = Email, NormalizedUserName = Email.ToUpperInvariant(),
            Email = Email, NormalizedEmail = Email.ToUpperInvariant(), EmailConfirmed = true, SecurityStamp = "test"
        };
        var password = Guid.NewGuid().ToString("N") + "!Aa1";
        user.PasswordHash = new PasswordHasher<ApplicationUser>().HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var recovery = Redirect(await Authorize(client, Login, "GitHub"));
        var retry = await Post(client, recovery, await client.GetStringAsync(recovery), "Input.Email", Email, "wrong");
        var html = await retry.Content.ReadAsStringAsync();
        Assert.Contains("Invalid login attempt", html);
        Assert.Contains("ExternalLogins", html);
        Assert.Empty(await db.UserLogins.ToListAsync());
        var linkPage = Redirect(await Post(client, recovery, html, "Input.Email", Email, password));
        Assert.StartsWith(Manage, linkPage);
        Assert.Empty(await db.UserLogins.ToListAsync());
        Assert.Equal("/", Redirect(await Authorize(client, linkPage, "GitHub", link: true)));
        Assert.Equal(user.Id, (await db.UserLogins.SingleAsync()).UserId);
        await SignOut(client);
        Assert.Equal("/", Redirect(await Authorize(client, Login, "GitHub")));
        Assert.Single(await db.Users.ToListAsync());
    });

    [DedicationSqlFact]
    public Task MatchingGitHubEmailRequiresSignInThenExplicitLinkAndPreservesLibrary() => WithSite(async (client, db) =>
    {
        var user = new ApplicationUser
        {
            Id = "original", UserName = Email, NormalizedUserName = Email.ToUpperInvariant(),
            Email = Email, NormalizedEmail = Email.ToUpperInvariant(), EmailConfirmed = true, SecurityStamp = "test"
        };
        db.Users.Add(user);
        db.UserLogins.Add(new() { UserId = user.Id, LoginProvider = "Google", ProviderKey = "g1", ProviderDisplayName = "Google" });
        await db.SaveChangesAsync();
        var start = QueryHelpers.AddQueryString(Login, "returnUrl", Destination);
        var recovery = Redirect(await Authorize(client, start, "GitHub"));
        Assert.StartsWith(Login, recovery);
        Assert.Equal(recovery, Redirect(await Authorize(client, recovery, "GitHub")));
        Assert.Contains("Connect GitHub", await client.GetStringAsync(recovery));
        Assert.Single(await db.UserLogins.ToListAsync());
        Redirect(await client.GetAsync("/Library"));
        var linkPage = Redirect(await Authorize(client, recovery, "Google"));
        Assert.StartsWith(Manage, linkPage);
        Assert.Contains("Connect GitHub", await client.GetStringAsync(linkPage));
        Assert.Single(await db.UserLogins.ToListAsync());
        var retry = Redirect(await Authorize(client, linkPage, "GitHub", link: true, cancel: true));
        Assert.StartsWith(Manage, retry);
        Assert.Single(await db.UserLogins.ToListAsync());
        Assert.Equal(Destination, Redirect(await Authorize(client, retry, "GitHub", link: true)));
        Assert.Equal(user.Id, (await db.UserLogins.SingleAsync(l => l.LoginProvider == "GitHub")).UserId);
        await SignOut(client);
        Assert.Equal(Destination, Redirect(await Authorize(client, start, "GitHub")));
        Assert.Single(await db.Users.ToListAsync());
    });
}

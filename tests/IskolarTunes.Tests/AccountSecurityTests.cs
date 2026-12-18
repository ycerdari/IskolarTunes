using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace IskolarTunes.Tests;

public class AccountSecurityTests
{
    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddHttpContextAccessor();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentity<ApplicationUser, IdentityRole>(o => o.SignIn.RequireConfirmedAccount = true)
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddSignInManager<AccountSignInManager>()
            .AddDefaultTokenProviders();
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("suspended")]
    [InlineData("archived")]
    [InlineData("changed-stamp")]
    [InlineData("unconfirmed")]
    [InlineData("active")]
    public async Task ApplicationRequestsCheckCurrentSessionState(string state)
    {
        await using var services = Services();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var user = new ApplicationUser
        {
            Id = "session", EmailConfirmed = state != "unconfirmed", SecurityStamp = "current",
            AdminSuspendedAt = state == "suspended" ? DateTime.UtcNow : null,
            AdminArchivedAt = state == "archived" ? DateTime.UtcNow : null
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var options = services.GetRequiredService<IOptions<IdentityOptions>>();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Method = "POST";
        http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new ControllerActionDescriptor()), "test"));
        http.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(options.Value.ClaimsIdentity.SecurityStampClaimType, state == "changed-stamp" ? "old" : "current")
        ], "test"));
        var executed = false;
        await new AccountSecurity(_ => { executed = true; return Task.CompletedTask; }).InvokeAsync(http, db, options);
        Assert.Equal(state == "active", executed);
        Assert.Equal(executed ? 200 : 401, http.Response.StatusCode);
        Assert.Equal(executed, http.User.Identity!.IsAuthenticated);
    }

    [Fact]
    public async Task ExistingAccountCanConfirmWithoutRecreatingItAndSuspensionStillBlocksSignIn()
    {
        await using var services = Services();
        var manager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = services.GetRequiredService<SignInManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = "verify", Email = "verify@example.invalid" };
        Assert.True((await manager.CreateAsync(user)).Succeeded);
        Assert.False(await signIn.CanSignInAsync(user));
        var token = await manager.GenerateEmailConfirmationTokenAsync(user);
        Assert.True((await manager.ConfirmEmailAsync(user, token)).Succeeded);
        Assert.True(await signIn.CanSignInAsync(user));
        user.AdminSuspendedAt = DateTime.UtcNow;
        Assert.False(await signIn.CanSignInAsync(user));
        user.AdminSuspendedAt = null;
        user.AdminArchivedAt = DateTime.UtcNow;
        Assert.False(await signIn.CanSignInAsync(user));
    }

    [Theory]
    [InlineData("Google", "true", true)]
    [InlineData("Google", "false", false)]
    [InlineData("Google", null, false)]
    [InlineData("GitHub", null, true)]
    [InlineData("Microsoft", null, false)]
    [InlineData("Other", "true", false)]
    public void ExternalEmailEvidenceIsProviderSpecific(string provider, string? verified, bool expected)
    {
        var identity = new ClaimsIdentity();
        if (verified != null) identity.AddClaim(new Claim("google:email_verified", verified));
        var info = new ExternalLoginInfo(new ClaimsPrincipal(identity), provider, "key", provider);
        Assert.False(AccountSecurity.ProviderConfirmed(info));
        identity.AddClaim(new Claim(ClaimTypes.Email, "test@example.invalid"));
        Assert.Equal(expected, AccountSecurity.ProviderConfirmed(info));
    }
}

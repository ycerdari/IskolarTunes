using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using IskolarTunes.Authorization;
using IskolarTunes.Data;
using IskolarTunes.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.MicrosoftAccount;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);
var maxAudioUploadBytes = builder.Configuration.GetValue<long?>("Uploads:MaxBytes") ?? 30 * 1024 * 1024;
var maxUploadRequestBytes = checked(maxAudioUploadBytes + 3 * 1024 * 1024 + 1024 * 1024);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxUploadRequestBytes);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = maxUploadRequestBytes);

Task HandleExternalAuthenticationFailure(RemoteFailureContext context)
{
    var logger = context.HttpContext.RequestServices
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("ExternalAuthentication");
    logger.LogWarning(context.Failure, "External provider authentication failed.");

    context.HandleResponse();
    var redirectUrl = context.Properties?.RedirectUri;
    if (!string.IsNullOrWhiteSpace(redirectUrl)
        && redirectUrl.StartsWith("/", StringComparison.Ordinal)
        && !redirectUrl.StartsWith("//", StringComparison.Ordinal))
    {
        var separator = redirectUrl.Contains('?') ? '&' : '?';
        context.Response.Redirect($"{redirectUrl}{separator}remoteError=provider_error");
    }
    else
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
    }

    return Task.CompletedTask;
}

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.User.RequireUniqueEmail = true;

    options.Password.RequiredLength = 10;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, AppClaimsPrincipalFactory>();
builder.Services.Configure<SecurityStampValidatorOptions>(o =>
    o.ValidationInterval = TimeSpan.FromMinutes(1));

var externalAuthentication = builder.Services.AddAuthentication();
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
{
    externalAuthentication.AddGoogle("Google", options =>
    {
        options.ClientId = googleClientId;
        options.ClientSecret = googleClientSecret;
        options.CallbackPath = "/signin-google";
        options.Events.OnRemoteFailure = HandleExternalAuthenticationFailure;
    });
}

var microsoftClientId = builder.Configuration["Authentication:Microsoft:ClientId"];
var microsoftClientSecret = builder.Configuration["Authentication:Microsoft:ClientSecret"];
if (!string.IsNullOrWhiteSpace(microsoftClientId) && !string.IsNullOrWhiteSpace(microsoftClientSecret))
{
    externalAuthentication.AddMicrosoftAccount("Microsoft", options =>
    {
        options.ClientId = microsoftClientId;
        options.ClientSecret = microsoftClientSecret;
        options.CallbackPath = "/signin-microsoft";
        options.Events.OnRemoteFailure = HandleExternalAuthenticationFailure;
    });
}

var githubClientId = builder.Configuration["Authentication:GitHub:ClientId"];
var githubClientSecret = builder.Configuration["Authentication:GitHub:ClientSecret"];
if (!string.IsNullOrWhiteSpace(githubClientId) && !string.IsNullOrWhiteSpace(githubClientSecret))
{
    externalAuthentication.AddOAuth("GitHub", options =>
    {
        options.ClientId = githubClientId;
        options.ClientSecret = githubClientSecret;
        options.CallbackPath = "/signin-github";
        options.AuthorizationEndpoint = "https://github.com/login/oauth/authorize";
        options.TokenEndpoint = "https://github.com/login/oauth/access_token";
        options.UserInformationEndpoint = "https://api.github.com/user";
        options.Scope.Add("read:user");
        options.Scope.Add("user:email");
        options.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "id");
        options.ClaimActions.MapJsonKey(ClaimTypes.Name, "name");
        options.Events.OnRemoteFailure = HandleExternalAuthenticationFailure;
        options.Events.OnCreatingTicket = async context =>
        {
            using var userRequest = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
            userRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            userRequest.Headers.UserAgent.ParseAdd("IskolarTunes/1.0");
            userRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
            using var userResponse = await context.Backchannel.SendAsync(userRequest, context.HttpContext.RequestAborted);
            userResponse.EnsureSuccessStatusCode();
            await using var userStream = await userResponse.Content.ReadAsStreamAsync(context.HttpContext.RequestAborted);
            using var userJson = await JsonDocument.ParseAsync(userStream, cancellationToken: context.HttpContext.RequestAborted);
            context.RunClaimActions(userJson.RootElement);

            using var emailRequest = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/user/emails");
            emailRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            emailRequest.Headers.UserAgent.ParseAdd("IskolarTunes/1.0");
            emailRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
            using var emailResponse = await context.Backchannel.SendAsync(emailRequest, context.HttpContext.RequestAborted);
            emailResponse.EnsureSuccessStatusCode();
            await using var emailStream = await emailResponse.Content.ReadAsStreamAsync(context.HttpContext.RequestAborted);
            using var emailJson = await JsonDocument.ParseAsync(emailStream, cancellationToken: context.HttpContext.RequestAborted);

            var verifiedEmail = emailJson.RootElement.EnumerateArray()
                .Where(email => email.TryGetProperty("verified", out var verified) && verified.GetBoolean())
                .OrderByDescending(email => email.TryGetProperty("primary", out var primary) && primary.GetBoolean())
                .Select(email => email.TryGetProperty("email", out var value) ? value.GetString() : null)
                .FirstOrDefault(email => !string.IsNullOrWhiteSpace(email));

            if (verifiedEmail != null)
                context.Identity!.AddClaim(new Claim(ClaimTypes.Email, verifiedEmail));
        };
    });
}

builder.Services.AddRazorPages(options =>
{
    var rateLimitedPages = new[]
    {
        "/Account/Login",
        "/Account/LoginWith2fa",
        "/Account/LoginWithRecoveryCode",
        "/Account/ArtistLogin",
        "/Account/ArtistRegister",
        "/Account/Register",
        "/Account/ExternalLogin",
        "/Account/ForgotPassword",
        "/Account/ResendEmailConfirmation",
        "/Account/ResetPassword"
    };

    foreach (var page in rateLimitedPages)
    {
        options.Conventions.AddAreaPageRouteModelConvention("Identity", page, model =>
        {
            foreach (var selector in model.Selectors)
                selector.EndpointMetadata.Add(new EnableRateLimitingAttribute("auth"));
        });
    }
});

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
});

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddScoped<UserSettingsService>();
builder.Services.AddScoped<LibraryService>();
builder.Services.AddScoped<FollowService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<NotificationInboxService>();
builder.Services.AddScoped<CollectionService>();
builder.Services.AddScoped<PlaylistEditor>();
builder.Services.AddScoped<SmartMixService>();
builder.Services.AddScoped<SharedPlayback>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ListeningRooms>();
builder.Services.AddScoped<CatalogueService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<ListenerProfileService>();
builder.Services.AddScoped<ListenerPhotoService>();
builder.Services.AddScoped<ArtistSettingsService>();
builder.Services.AddScoped<DedicationService>();
builder.Services.AddScoped<TrackMetadataService>();
builder.Services.AddScoped<TrackUploadService>();
builder.Services.AddHostedService<AudioVariants>();
builder.Services.AddScoped<ArtistAccountService>();
builder.Services.AddScoped<AdminManagementService>();
builder.Services.AddScoped<AdminContentService>();
builder.Services.AddScoped<AdminDashboardService>();
builder.Services.AddScoped<AdminAccountTransferService>();
builder.Services.AddScoped<DatabaseSeeder>();
builder.Services.AddScoped<IAuthorizationHandler, ApprovedArtistHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AnyArtist", policy => policy.RequireRole(RoleNames.Artist));
    options.AddPolicy("ApprovedArtist", policy =>
    {
        policy.RequireRole(RoleNames.Artist);
        policy.AddRequirements(new ApprovedArtistRequirement());
    });
});

builder.Services.AddScoped<LoginAlertService>();
builder.Services.ConfigureApplicationCookie(options =>
{
    var previous = options.Events.OnSignedIn;
    options.Events.OnSignedIn = async ctx =>
    {
        await previous(ctx);

        // Only real sign-ins. Refreshing an existing session keeps its old issue time.
        if (ctx.Properties.IssuedUtc is { } issued
            && DateTimeOffset.UtcNow - issued > TimeSpan.FromSeconds(30)) return;

        var alerts = ctx.HttpContext.RequestServices.GetRequiredService<LoginAlertService>();
        await alerts.HandleSignInAsync(ctx.HttpContext, ctx.Principal!);
    };
});

// Use Identity's normal security-stamp validation interval to avoid a SQL query on every request.

// Slows down automated login/registration attacks (per IP address)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddTransient<IEmailSender, SmtpEmailSender>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var seeder = scope.ServiceProvider
        .GetRequiredService<DatabaseSeeder>();

    var isAzure = !string.IsNullOrWhiteSpace(
        Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME"));

    if (!isAzure)
    {
        await seeder.SeedAsync();
    }
    else
    {
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var connection = db.Database.GetDbConnection();

        var logger = scope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("AzureSqlStartup");

        using var warmup = new CancellationTokenSource(
            TimeSpan.FromSeconds(90));

        const int maxAttempts = 6;

        try
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    warmup.Token.ThrowIfCancellationRequested();

                    logger.LogInformation(
                        "Opening Azure SQL connection. Attempt {Attempt}.",
                        attempt);

                    await connection.OpenAsync(warmup.Token);

                    logger.LogInformation(
                        "Azure SQL connection established.");

                    break;
                }
                catch (SqlException ex) when (
                    attempt < maxAttempts &&
                    !warmup.IsCancellationRequested &&
                    (ex.Number is 40613 or 40197 or 40501 or -2))
                {
                    var delay = TimeSpan.FromSeconds(
                        Math.Min(20, 5 * Math.Pow(2, attempt - 1)));

                    logger.LogWarning(
                        "Temporary Azure SQL error {ErrorNumber}. " +
                        "Retrying in {DelaySeconds} seconds.",
                        ex.Number,
                        delay.TotalSeconds);

                    await connection.CloseAsync();

                    await Task.Delay(delay, warmup.Token);
                }
            }

            await seeder.SeedAsync();

            logger.LogInformation(
                "IskolarTunes database initialization completed.");
        }
        finally
        {
            await connection.CloseAsync();
        }
    }
}

app.Use(async (context, next) =>
{
    var h = context.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    var scriptSrc = context.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment()
     ? "'self' 'unsafe-inline'"
     : "'self'";
    var mediaSrc = context.Request.Path.StartsWithSegments("/device") ? "'self' blob:" : "'self'";
    h["Content-Security-Policy"] =
        $"default-src 'self'; script-src {scriptSrc}; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        $"img-src 'self' data:; media-src {mediaSrc}; object-src 'none'; base-uri 'self'; " +
        "form-action 'self' https://accounts.google.com https://github.com; frame-ancestors 'none'";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/Status/{0}");
app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();

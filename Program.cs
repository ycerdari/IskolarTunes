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
    logger.LogWarning("External sign-in failed for {Provider} on request {RequestId} ({FailureType}).",
        context.Scheme.Name, context.HttpContext.TraceIdentifier, context.Failure?.GetType().Name);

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
        // Lost state has no trusted return URL. Start again through the local error handler.
        context.Response.Redirect($"{context.Request.PathBase}/Identity/Account/ExternalLogin?handler=Callback&remoteError=provider_error");
    }

    return Task.CompletedTask;
}

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found. Configure it with .NET User Secrets for local development (see README.md).");

// EF uses savepoints for nested SaveChanges during account and moderation transactions.
// Older local connection strings enabled MARS, which prevents SQL Server savepoints.
var sql = new SqlConnectionStringBuilder(connectionString) { MultipleActiveResultSets = false };
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(sql.ConnectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = true;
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
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddSignInManager<AccountSignInManager>();
builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, AppClaimsPrincipalFactory>();
builder.Services.Configure<SecurityStampValidatorOptions>(o =>
{
    o.ValidationInterval = TimeSpan.FromMinutes(1);
    o.OnRefreshingPrincipal = context =>
    {
        if (context.CurrentPrincipal?.HasClaim("amr", "mfa") == true
            && context.NewPrincipal?.Identity is ClaimsIdentity identity && !identity.HasClaim("amr", "mfa"))
            identity.AddClaim(new Claim("amr", "mfa"));
        return Task.CompletedTask;
    };
});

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
        // Ask Google to show its chooser even with a single active browser account.
        options.AdditionalAuthorizationParameters["prompt"] = "select_account";
        options.ClaimActions.MapJsonKey("google:email_verified", "verified_email");
        options.ClaimActions.MapJsonKey("google:email_verified", "email_verified");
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
    externalAuthentication.AddOAuth("GitHub", "GitHub", options =>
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
        options.ClaimActions.MapJsonKey("github:login", "login");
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
        "/Account/Manage/EnableAuthenticator",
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

// Slows down automated login/registration attacks (per IP address)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("copyright", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 3, Window = TimeSpan.FromMinutes(10) }));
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
builder.Services.AddTransient<IEmailDelivery, SmtpEmailSender>();

// Azure must start listening even if its serverless database is paused.
// The explicit flag also permits a disposable local integration test.
var useOnDemandDatabaseRecovery = !string.IsNullOrWhiteSpace(
    Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME"))
    || builder.Configuration.GetValue<bool>("Availability:UseOnDemandRecovery");
if (useOnDemandDatabaseRecovery)
    builder.Services.AddSingleton<AzureDatabaseRecovery>();

var app = builder.Build();

// Keep the existing local development initialization behavior by default.
if (!useOnDemandDatabaseRecovery)
{
    await using var scope = app.Services.CreateAsyncScope();
    var applyMigrations = builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup");
    if (DevelopmentDatabaseStartup.CanApplyMigrations(app.Environment.IsDevelopment(), applyMigrations,
            useOnDemandDatabaseRecovery, connectionString))
    {
        app.Logger.LogInformation("Applying pending migrations to the configured local development database.");
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
    }
    else if (applyMigrations)
    {
        app.Logger.LogWarning("Automatic migrations were skipped: they are allowed only in Development with a local SQL Server.");
    }

    try
    {
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
    }
    catch (SqlException exception) when (app.Environment.IsDevelopment() && exception.Number is 4060 or 208 or 207)
    {
        throw new InvalidOperationException(
            "The development database is missing or has an outdated schema. Check DefaultConnection and apply EF Core migrations to your intended local SQL Server (see README.md).",
            exception);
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
    // File previews use temporary object URLs only in the Studio track forms.
    var path = context.Request.Path;
    var preview = path.StartsWithSegments("/studio/upload") ||
        (path.StartsWithSegments("/studio/tracks") && path.Value!.TrimEnd('/').EndsWith("/edit", StringComparison.OrdinalIgnoreCase));
    var imageSrc = preview ? "'self' data: blob:" : "'self' data:";
    var mediaSrc = preview || path.StartsWithSegments("/device") ? "'self' blob:" : "'self'";
    h["Content-Security-Policy"] =
        $"default-src 'self'; script-src {scriptSrc}; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        $"img-src {imageSrc}; media-src {mediaSrc}; object-src 'none'; base-uri 'self'; " +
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

// SqlClient can report a disconnected reader as SQL error zero instead of
// OperationCanceledException. Do not render a second page for a departed client.
app.Use(async (context, next) =>
{
    try { await next(); }
    catch (SqlException ex) when (RecoveryPolicy.IsAbortedRead(context.Request, ex.Number)
        && ex.Errors.Cast<SqlError>().All(error => error.Number == 0))
    {
        app.Logger.LogDebug("Client disconnected during SQL read on request {RequestId}.", context.TraceIdentifier);
        if (!context.Response.HasStarted)
            context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
    }
});

app.UseStatusCodePagesWithReExecute("/Home/Status/{0}");
app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();

// Before authentication: Identity's security stamp lookup can also require SQL.
if (useOnDemandDatabaseRecovery)
    app.UseMiddleware<AzureAvailabilityMiddleware>();

app.UseAuthentication();
app.UseMiddleware<AccountSecurity>();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();

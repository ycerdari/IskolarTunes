using System.Security.Claims;
using IskolarTunes.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IskolarTunes.Services;

public sealed class AccountSignInManager(
    UserManager<ApplicationUser> users, IHttpContextAccessor context,
    IUserClaimsPrincipalFactory<ApplicationUser> factory, IOptions<IdentityOptions> options,
    ILogger<SignInManager<ApplicationUser>> logger, IAuthenticationSchemeProvider schemes,
    IUserConfirmation<ApplicationUser> confirmation)
    : SignInManager<ApplicationUser>(users, context, factory, options, logger, schemes, confirmation)
{
    public override Task<bool> CanSignInAsync(ApplicationUser user) =>
        user.AdminSuspendedAt != null || user.AdminArchivedAt != null
            ? Task.FromResult(false) : base.CanSignInAsync(user);

    public override async Task<bool> IsTwoFactorClientRememberedAsync(ApplicationUser user) =>
        !await UserManager.IsInRoleAsync(user, RoleNames.Admin) && await base.IsTwoFactorClientRememberedAsync(user);
}

public sealed class AccountSecurity(RequestDelegate next)
{
    public const string Enrolled = "iskolartunes:authenticator";
    public const string Enrollment = "/Account/Manage/EnableAuthenticator";

    public static bool ProviderConfirmed(ExternalLoginInfo info) =>
        !string.IsNullOrWhiteSpace(info.Principal.FindFirstValue(ClaimTypes.Email)) &&
        (info.LoginProvider == "GitHub" || (info.LoginProvider == "Google" &&
            string.Equals(info.Principal.FindFirstValue("google:email_verified"), "true", StringComparison.OrdinalIgnoreCase)));

    public async Task InvokeAsync(HttpContext http, ApplicationDbContext db, IOptions<IdentityOptions> options)
    {
        // Static assets and anonymous visitors do not require an account lookup.
        var endpoint = http.GetEndpoint();
        var principal = http.User;
        var page = endpoint?.Metadata.GetMetadata<PageActionDescriptor>()?.ViewEnginePath;
        if (principal.Identity?.IsAuthenticated != true ||
            (page == null && endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>() == null))
        {
            await next(http);
            return;
        }

        var id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var stamp = principal.FindFirstValue(options.Value.ClaimsIdentity.SecurityStampClaimType);
        // The user query filter excludes suspended and archived accounts. A role change
        // rotates the stamp, so even a recently issued session is revoked immediately.
        var account = await db.Users.AsNoTracking().Where(u => u.Id == id && u.EmailConfirmed)
            .Select(u => new { u.SecurityStamp, u.TwoFactorEnabled }).SingleOrDefaultAsync(http.RequestAborted);

        var admin = principal.IsInRole(RoleNames.Admin);
        if (account == null || string.IsNullOrEmpty(stamp) || account.SecurityStamp != stamp
            || (admin && (!principal.HasClaim(c => c.Type == Enrolled)
                || (account.TwoFactorEnabled && !principal.HasClaim("amr", "mfa")))))
        {
            await http.SignOutAsync(IdentityConstants.ApplicationScheme);
            http.User = new ClaimsPrincipal(new ClaimsIdentity());
            if (HttpMethods.IsGet(http.Request.Method))
                http.Response.Redirect(http.Request.PathBase + "/Identity/Account/Login");
            else http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (admin)
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!account.TwoFactorEnabled && page is not (Enrollment or "/Account/Logout"))
            {
                if (HttpMethods.IsGet(http.Request.Method))
                    http.Response.Redirect(http.Request.PathBase + "/Identity" + Enrollment);
                else http.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            if (page == "/Account/Manage/Disable2fa")
            {
                http.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }
        await next(http);
    }
}

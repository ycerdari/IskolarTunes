// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using IskolarTunes.Data;
using IskolarTunes.Services;

namespace IskolarTunes.Areas.Identity.Pages.Account;

[AllowAnonymous]
public class ExternalLoginModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IUserStore<ApplicationUser> _userStore;
    private readonly IUserEmailStore<ApplicationUser> _emailStore;
    private readonly IEmailSender _emailSender;
    private readonly ApplicationDbContext _db;
    private readonly ArtistAccountService _artists;
    private readonly TimeProvider _clock;
    private readonly ILogger<ExternalLoginModel> _logger;

    public ExternalLoginModel(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        IUserStore<ApplicationUser> userStore,
        ILogger<ExternalLoginModel> logger,
        IEmailSender emailSender,
        ApplicationDbContext db,
        ArtistAccountService artists,
        TimeProvider clock)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _userStore = userStore;
        _emailStore = GetEmailStore();
        _logger = logger;
        _emailSender = emailSender;
        _db = db;
        _artists = artists;
        _clock = clock;
    }

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    [BindProperty]
    public InputModel Input { get; set; } = new();

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    public string? ProviderDisplayName { get; set; }

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    public string? ReturnUrl { get; set; }

    public string? GitHubId { get; private set; }
    public string? GitHubName { get; private set; }

    public bool IsArtistRegistration { get; private set; }

    public IReadOnlyList<SelectListItem> Colleges { get; private set; } = Array.Empty<SelectListItem>();

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    [TempData]
    public string? ErrorMessage { get; set; }

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    public class InputModel : IskolarTunes.ViewModels.ArtistEvidence
    {
        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [Required]
        [EmailAddress]
        public string Email { get; set; } = default!;

        [StringLength(60)]
        public string? StageName { get; set; }

        [StringLength(100)]
        public string? FullName { get; set; }

        [StringLength(100)]
        public string? College { get; set; }

        [StringLength(100)]
        public string? CollegeOther { get; set; }
    }

    public IActionResult OnGet() => RedirectToPage("./Login");

    public async Task<IActionResult> OnPostAsync(string provider, string? returnUrl = null, bool isArtist = false, bool isRegistration = false)
    {
        var schemes = await _signInManager.GetExternalAuthenticationSchemesAsync();
        if (!schemes.Any(scheme => scheme.Name == provider))
            return RedirectToEntryPage(isArtist, "That external sign-in provider is not available.", isRegistration);

        isRegistration &= isArtist;
        returnUrl = isArtist
            ? Url.Page("./ArtistLogin", pageHandler: "Complete")
            : Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");
        var redirectUrl = Url.Page("./ExternalLogin", pageHandler: "Callback", values: new { returnUrl, isArtist, isRegistration });
        var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
        return new ChallengeResult(provider, properties);
    }

    public async Task<IActionResult> OnGetCallbackAsync(string? returnUrl = null, string? remoteError = null, bool isArtist = false, bool isRegistration = false)
    {
        isRegistration &= isArtist;
        returnUrl = isArtist
            ? Url.Page("./ArtistLogin", pageHandler: "Complete")
            : Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");
        if (remoteError != null)
        {
            _logger.LogWarning("External sign-in callback failed on request {RequestId}.", HttpContext.TraceIdentifier);
            return RedirectToEntryPage(isArtist, "Sign-in did not finish. Please start again from this page and use the same browser tab.", isRegistration, returnUrl);
        }
        var info = await _signInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            return RedirectToEntryPage(isArtist, "Error loading external login information.", isRegistration);
        }

        var result = await _signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: false);
        if (result.Succeeded)
        {
            _logger.LogInformation("{Name} logged in with {LoginProvider} provider.", info.Principal.Identity?.Name, info.LoginProvider);
            return LocalRedirect(returnUrl ?? Url.Content("~/")!);
        }
        if (result.RequiresTwoFactor)
        {
            return RedirectToPage("./LoginWith2fa", new { ReturnUrl = returnUrl, RememberMe = false });
        }
        if (result.IsNotAllowed)
            return RedirectToEntryPage(isArtist, "Sign-in unavailable. Confirm your email or request a new confirmation link.", isRegistration);
        if (result.IsLockedOut)
        {
            return RedirectToPage("./Lockout");
        }

        if (isArtist && !isRegistration)
            return RedirectToEntryPage(true, "This provider is not linked to an artist account. Use artist sign-in or create an artist account.");

        var email = info.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
            return RedirectToEntryPage(isArtist, info.LoginProvider == "GitHub"
                ? "Verify an email in GitHub Settings under Emails, then try GitHub again."
                : "This provider did not supply an email address. Please use another sign-in method.", isRegistration, returnUrl);

        if (await EmailAlreadyInUseAsync(email))
            return await ResolveEmailConflictAsync(info, isArtist, returnUrl);

        ReturnUrl = returnUrl;
        ProviderDisplayName = info.ProviderDisplayName;
        IsArtistRegistration = isRegistration;
        if (isRegistration)
            PopulateColleges();
        Input = new InputModel { Email = email };
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmationAsync(string? returnUrl = null, bool isArtist = false)
    {
        IsArtistRegistration = isArtist;
        returnUrl = isArtist
            ? Url.Page("./ArtistLogin", pageHandler: "Complete")
            : Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");
        var info = await _signInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            ErrorMessage = "Error loading external login information during confirmation.";
            return RedirectToEntryPage(isArtist, ErrorMessage, isArtist);
        }

        var externalEmail = info.Principal.FindFirstValue(ClaimTypes.Email);
        string? verifiedEmail = null;
        if (string.IsNullOrWhiteSpace(externalEmail) || !new EmailAddressAttribute().IsValid(externalEmail))
        {
            ModelState.AddModelError("Input.Email", "Your external provider must supply a valid verified email address.");
        }
        else if (!string.Equals(Input.Email?.Trim(), externalEmail, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("Input.Email", "Use the email address verified by your external provider.");
        }
        else
        {
            verifiedEmail = externalEmail;
        }

        string? college = null;
        if (isArtist)
        {
            Input.StageName = Input.StageName?.Trim();
            Input.FullName = Input.FullName?.Trim();
            Input.CollegeOther = Input.CollegeOther?.Trim();
            if (string.IsNullOrWhiteSpace(Input.StageName))
                ModelState.AddModelError("Input.StageName", "Enter your stage name.");
            if (string.IsNullOrWhiteSpace(Input.FullName) || Input.FullName.Length < 2)
                ModelState.AddModelError("Input.FullName", "Enter your full name.");
            if (!IsValidArtistCollege(Input.College))
                ModelState.AddModelError("Input.College", "Choose a valid college or department.");
            else if (Input.College == IskolarTunes.Models.Colleges.Other && string.IsNullOrWhiteSpace(Input.CollegeOther))
                ModelState.AddModelError("Input.CollegeOther", "Enter the name of your college or department.");
            Input.ValidateEvidence(ModelState);

            college = Input.College switch
            {
                IskolarTunes.Models.Colleges.None => null,
                IskolarTunes.Models.Colleges.Other => Input.CollegeOther,
                _ => Input.College
            };
            PopulateColleges();
        }

        if (ModelState.IsValid && verifiedEmail is not null)
        {
            if (await EmailAlreadyInUseAsync(verifiedEmail))
            {
                return await ResolveEmailConflictAsync(info, isArtist, returnUrl);
            }
            else
            {
                var user = CreateUser();
                user.EmailConfirmed = IskolarTunes.Services.AccountSecurity.ProviderConfirmed(info);
                var displayName = info.Principal.FindFirstValue(ClaimTypes.Name)?.Trim();
                user.FullName = isArtist
                    ? Input.FullName!.Trim()
                    : string.IsNullOrWhiteSpace(displayName)
                        ? verifiedEmail[..verifiedEmail.IndexOf('@')]
                        : displayName[..Math.Min(displayName.Length, 100)];
                user.College = college;

                await _userStore.SetUserNameAsync(user, verifiedEmail, CancellationToken.None);
                await _emailStore.SetEmailAsync(user, verifiedEmail, CancellationToken.None);

                await using var transaction = await _db.Database.BeginTransactionAsync();
                var result = await _userManager.CreateAsync(user);
                if (result.Succeeded)
                    result = await _userManager.AddToRoleAsync(user, RoleNames.Listener);
                if (result.Succeeded && isArtist)
                    result = await _userManager.AddToRoleAsync(user, RoleNames.Artist);
                if (result.Succeeded)
                    result = await _userManager.AddLoginAsync(user, info);

                if (result.Succeeded && isArtist)
                {
                    var profileResult = await _artists.CreatePendingProfileAsync(user.Id, Input.StageName, Input);
                    if (!profileResult.Ok)
                    {
                        ModelState.AddModelError("Input.StageName", profileResult.Message!);
                        await transaction.RollbackAsync();
                        ProviderDisplayName = info.ProviderDisplayName;
                        ReturnUrl = returnUrl;
                        return Page();
                    }
                }

                if (result.Succeeded)
                {
                    await transaction.CommitAsync();
                    await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                    _logger.LogInformation("User created an {AccountType} account using {Name} provider.", isArtist ? "artist" : "listener", info.LoginProvider);

                    if (!user.EmailConfirmed)
                    {
                        await IskolarTunes.Services.ConfirmationMail.SendAsync(_userManager, _emailSender, Url, Request.Scheme, user);
                        return RedirectToPage("./RegisterConfirmation");
                    }

                    await _signInManager.SignInAsync(user, isPersistent: false, info.LoginProvider);
                    return isArtist
                        ? RedirectToPage("./ArtistPending")
                        : LocalRedirect(returnUrl ?? Url.Content("~/")!);
                }

                await transaction.RollbackAsync();
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
            }
        }

        ProviderDisplayName = info.ProviderDisplayName;
        ReturnUrl = returnUrl;
        return Page();
    }

    private Task<bool> EmailAlreadyInUseAsync(string email)
    {
        var normalizedEmail = _userManager.NormalizeEmail(email);
        return _db.Users.IgnoreQueryFilters()
            .AnyAsync(user => user.NormalizedEmail == normalizedEmail, HttpContext.RequestAborted);
    }

    private static bool IsValidArtistCollege(string? college) =>
        IskolarTunes.Models.Colleges.ArtistRegistrationChoices.Contains(college, StringComparer.Ordinal);

    private void PopulateColleges() => Colleges = IskolarTunes.Models.Colleges.ArtistRegistrationChoices
        .Select(college => new SelectListItem(college, college))
        .Prepend(new SelectListItem("Select your college or department", string.Empty))
        .ToArray();

    // A verified GitHub email can suggest a link. The existing Google identity
    // must still authenticate, even when both providers return the same email.
    private async Task<ApplicationUser?> GoogleAccountForGitHubAsync(ExternalLoginInfo info)
    {
        if (info.LoginProvider != "GitHub" || User.Identity?.IsAuthenticated == true ||
            info.Principal.FindFirstValue(ClaimTypes.Email) is not { Length: > 0 } email)
            return null;

        var user = await _userManager.FindByEmailAsync(email);
        if (user == null || !user.EmailConfirmed || user.AdminSuspendedAt != null || user.AdminArchivedAt != null)
            return null;
        var logins = await _userManager.GetLoginsAsync(user);
        if (!logins.Any(x => x.LoginProvider == "Google") || logins.Any(x => x.LoginProvider == "GitHub"))
            return null;
        var schemes = await _signInManager.GetExternalAuthenticationSchemesAsync();
        return schemes.Any(s => s.Name == "Google") ? user : null;
    }

    private const string LinkUser = "IskolarTunes.Link.User";
    private const string LinkGitHub = "IskolarTunes.Link.GitHub";
    private const string LinkEmail = "IskolarTunes.Link.Email";
    private const string LinkDeadline = "IskolarTunes.Link.Deadline";

    public async Task<IActionResult> OnPostConnectGitHubAsync(string githubId, string? returnUrl = null)
    {
        returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");
        var github = await _signInManager.GetExternalLoginInfoAsync();
        // A newer sign-in in another tab can replace the external cookie.
        if (github == null || github.ProviderKey != githubId || await GoogleAccountForGitHubAsync(github) is not { } user)
            return RedirectToEntryPage(false, "GitHub was not connected. Start again with GitHub.", returnUrl: returnUrl);

        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        var callback = Url.Page("./ExternalLogin", "ConnectGitHubCallback", new { returnUrl });
        var properties = _signInManager.ConfigureExternalAuthenticationProperties("Google", callback);
        // These values travel in the middleware's protected Google state. Never
        // use the posted ID as the credential or carry an OAuth access token.
        properties.Items[LinkUser] = user.Id;
        properties.Items[LinkGitHub] = github.ProviderKey;
        properties.Items[LinkEmail] = user.NormalizedEmail;
        properties.Items[LinkDeadline] = _clock.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds().ToString();
        return new ChallengeResult("Google", properties);
    }

    public async Task<IActionResult> OnGetConnectGitHubCallbackAsync(string? returnUrl = null, string? remoteError = null)
    {
        returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/")!;
        var google = remoteError == null ? await _signInManager.GetExternalLoginInfoAsync() : null;
        var state = google?.AuthenticationProperties?.Items;
        var user = google?.LoginProvider == "Google"
            ? await _userManager.FindByLoginAsync("Google", google.ProviderKey) : null;
        if (user == null || !user.EmailConfirmed || state == null ||
            !state.TryGetValue(LinkUser, out var target) || target != user.Id ||
            !state.TryGetValue(LinkEmail, out var email) || email != user.NormalizedEmail ||
            !state.TryGetValue(LinkGitHub, out var key) || string.IsNullOrWhiteSpace(key) ||
            !state.TryGetValue(LinkDeadline, out var deadline) || !long.TryParse(deadline, out var expires) ||
            expires <= _clock.GetUtcNow().ToUnixTimeSeconds())
        {
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            return RedirectToEntryPage(false, "GitHub was not connected. Start again with GitHub and choose your original Google account.", returnUrl: returnUrl);
        }

        var result = await _signInManager.ExternalLoginSignInAsync("Google", google!.ProviderKey,
            isPersistent: false, bypassTwoFactor: false);
        var manage = Url.Page("/Account/Manage/ExternalLogins", new { returnUrl });
        if (result.RequiresTwoFactor)
        {
            // Complete MFA before the standard authenticated linking flow.
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            TempData["StatusMessage"] = "Google verified. Choose Connect GitHub below to finish linking your account.";
            return RedirectToPage("./LoginWith2fa", new { ReturnUrl = manage, RememberMe = false });
        }
        if (result.IsLockedOut) return RedirectToPage("./Lockout");
        if (!result.Succeeded)
            return RedirectToEntryPage(false, "GitHub was not connected. Sign in with your existing account.", returnUrl: returnUrl);

        if ((await _userManager.GetLoginsAsync(user)).Any(x => x.LoginProvider == "GitHub"))
            return LocalRedirect(manage!);

        var connected = await _userManager.AddLoginAsync(user, new UserLoginInfo("GitHub", key, "GitHub"));
        if (!connected.Succeeded)
        {
            TempData["StatusMessage"] = "Error connecting GitHub. Review your sign-in methods and try again.";
            return LocalRedirect(manage!);
        }
        return LocalRedirect(returnUrl);
    }

    private async Task<IActionResult> ResolveEmailConflictAsync(ExternalLoginInfo info, bool isArtist, string? returnUrl)
    {
        var provider = info.LoginProvider;
        if (isArtist)
            return RedirectToEntryPage(true,
                $"This email already has an IskolarTunes account. Sign in to that account and connect {provider} under Linked accounts.",
                isRegistration: true);

        if (await GoogleAccountForGitHubAsync(info) != null)
        {
            GitHubId = info.ProviderKey;
            GitHubName = info.Principal.FindFirstValue("github:login") ?? info.ProviderKey;
            Input = new InputModel { Email = info.Principal.FindFirstValue(ClaimTypes.Email)! };
            ReturnUrl = returnUrl;
            return Page();
        }

        // An email match is not proof of ownership. Require the existing sign-in
        // method (including MFA), then let the user explicitly connect the provider.
        const string managePage = "/Account/Manage/ExternalLogins";
        var managePath = Url.Page(managePage)!;
        // Repeated attempts with the same unlinked provider must not nest return URLs.
        var destination = string.Equals(returnUrl?.Split('?', '#')[0], managePath, StringComparison.OrdinalIgnoreCase)
            ? returnUrl : Url.Page(managePage, new { returnUrl });
        return RedirectToEntryPage(false,
            $"This email already has an IskolarTunes account. Sign in the way you usually do, then choose Connect {provider} on the next page.",
            returnUrl: destination);
    }

    private IActionResult RedirectToEntryPage(bool isArtist, string errorMessage, bool isRegistration = false, string? returnUrl = null)
    {
        ErrorMessage = errorMessage;
        return isArtist
            ? isRegistration ? RedirectToPage("./ArtistRegister") : RedirectToPage("./ArtistLogin")
            : RedirectToPage("./Login", new { returnUrl });
    }

    private ApplicationUser CreateUser()
    {
        try
        {
            return Activator.CreateInstance<ApplicationUser>();
        }
        catch
        {
            throw new InvalidOperationException($"Can't create an instance of '{nameof(ApplicationUser)}'. " +
                $"Ensure that '{nameof(ApplicationUser)}' is not an abstract class and has a parameterless constructor, or alternatively " +
                $"override the external login page in /Areas/Identity/Pages/Account/ExternalLogin.cshtml");
        }
    }

    private IUserEmailStore<ApplicationUser> GetEmailStore()
    {
        if (!_userManager.SupportsUserEmail)
        {
            throw new NotSupportedException("The default UI requires a user store with email support.");
        }
        return (IUserEmailStore<ApplicationUser>)_userStore;
    }
}

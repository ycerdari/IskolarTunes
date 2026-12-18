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
    private readonly ILogger<ExternalLoginModel> _logger;

    public ExternalLoginModel(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        IUserStore<ApplicationUser> userStore,
        ILogger<ExternalLoginModel> logger,
        IEmailSender emailSender,
        ApplicationDbContext db,
        ArtistAccountService artists)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _userStore = userStore;
        _emailStore = GetEmailStore();
        _logger = logger;
        _emailSender = emailSender;
        _db = db;
        _artists = artists;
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
    public class InputModel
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

        public bool RightsConfirmed { get; set; }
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
            return RedirectToEntryPage(isArtist, "Sign-in did not finish. Please start again from this page and use the same browser tab.", isRegistration);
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
        if (result.IsLockedOut)
        {
            return RedirectToPage("./Lockout");
        }

        if (isArtist && !isRegistration)
            return RedirectToEntryPage(true, "This provider is not linked to an artist account. Use artist sign-in or create an artist account.");

        var email = info.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
            return RedirectToEntryPage(isArtist, "This provider did not supply an email address. Please use another sign-in method.", isRegistration);

        if (await EmailAlreadyInUseAsync(email))
            return RedirectToEntryPage(isArtist,
                "An account already uses this email. Sign in first, then link the provider in Settings > Security > Manage.",
                isRegistration);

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
            if (!Input.RightsConfirmed)
                ModelState.AddModelError("Input.RightsConfirmed", "Confirm that you own the rights to the music you upload.");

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
                ModelState.AddModelError(string.Empty, "An account already uses this email. Sign in first, then link the provider in Settings > Security > Manage.");
            }
            else
            {
                var user = CreateUser();
                user.EmailConfirmed = true;   // provider already verified this address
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
                    var profileResult = await _artists.CreatePendingProfileAsync(user.Id, Input.StageName);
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
                    _logger.LogInformation("User created an {AccountType} account using {Name} provider.", isArtist ? "artist" : "listener", info.LoginProvider);

                    var userId = await _userManager.GetUserIdAsync(user);
                    var code = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                    code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));
                    var callbackUrl = Url.Page(
                        "/Account/ConfirmEmail",
                        pageHandler: null,
                        values: new { area = "Identity", userId = userId, code = code },
                        protocol: Request.Scheme)!;

                    await _emailSender.SendEmailAsync(verifiedEmail, "Confirm your email",
                        $"Please confirm your account by <a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>clicking here</a>.");

                    if (_userManager.Options.SignIn.RequireConfirmedAccount)
                        return RedirectToPage("./RegisterConfirmation", new { Email = verifiedEmail });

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

    private IActionResult RedirectToEntryPage(bool isArtist, string errorMessage, bool isRegistration = false)
    {
        ErrorMessage = errorMessage;
        return isArtist
            ? isRegistration ? RedirectToPage("./ArtistRegister") : RedirectToPage("./ArtistLogin")
            : RedirectToPage("./Login");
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

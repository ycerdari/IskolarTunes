using System.ComponentModel.DataAnnotations;
using IskolarTunes.Data;
using Microsoft.AspNetCore.Authentication;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Areas.Identity.Pages.Account;

public class ArtistRegisterModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ArtistAccountService _artists;
    private readonly ILogger<ArtistRegisterModel> _logger;

    public ArtistRegisterModel(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ArtistAccountService artists,
        ILogger<ArtistRegisterModel> logger)
    {
        _db = db;
        _userManager = userManager;
        _signInManager = signInManager;
        _artists = artists;
        _logger = logger;
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public IReadOnlyList<SelectListItem> Colleges { get; private set; } = Array.Empty<SelectListItem>();
    public IList<AuthenticationScheme> ExternalLogins { get; private set; } = Array.Empty<AuthenticationScheme>();

    [TempData]
    public string? ErrorMessage { get; set; }

    public class InputModel
    {
        [Required, StringLength(60)]
        public string StageName { get; set; } = string.Empty;

        [Required, StringLength(100, MinimumLength = 2)]
        public string FullName { get; set; } = string.Empty;

        [Required, EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(100, MinimumLength = 10)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [DataType(DataType.Password)]
        [Compare(nameof(Password))]
        public string? ConfirmPassword { get; set; }

        [Required, StringLength(100)]
        public string College { get; set; } = string.Empty;

        [StringLength(100)]
        public string? CollegeOther { get; set; }

        public bool RightsConfirmed { get; set; }
    }

    public async Task OnGetAsync()
    {
        PopulateColleges();
        await LoadExternalLoginsAsync();
        if (!string.IsNullOrWhiteSpace(ErrorMessage))
            ModelState.AddModelError(string.Empty, ErrorMessage);
    }

    public async Task<IActionResult> OnPostAsync()
    {
        PopulateColleges();
        await LoadExternalLoginsAsync();
        Input.StageName = Input.StageName?.Trim() ?? string.Empty;
        Input.FullName = Input.FullName?.Trim() ?? string.Empty;
        Input.CollegeOther = Input.CollegeOther?.Trim();
        if (!Colleges.Any(item => item.Value == Input.College))
            ModelState.AddModelError("Input.College", "Choose a valid college or department.");
        else if (Input.College == IskolarTunes.Models.Colleges.Other && string.IsNullOrWhiteSpace(Input.CollegeOther))
            ModelState.AddModelError("Input.CollegeOther", "Enter the name of your college or department.");
        if (!Input.RightsConfirmed)
            ModelState.AddModelError("Input.RightsConfirmed", "Confirm that you own the rights to the music you upload.");

        if (!ModelState.IsValid) return Page();

        var normalizedEmail = _userManager.NormalizeEmail(Input.Email);
        if (await _db.Users.IgnoreQueryFilters()
            .AnyAsync(user => user.NormalizedEmail == normalizedEmail, HttpContext.RequestAborted))
        {
            ModelState.AddModelError(nameof(Input.Email), "An account already uses this email.");
            return Page();
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();
        var user = new ApplicationUser
        {
            UserName = Input.Email,
            Email = Input.Email,
            FullName = Input.FullName,
            College = Input.College switch
            {
                IskolarTunes.Models.Colleges.None => null,
                IskolarTunes.Models.Colleges.Other => Input.CollegeOther,
                _ => Input.College
            }
        };
        var createResult = await _userManager.CreateAsync(user, Input.Password);
        if (!createResult.Succeeded)
        {
            AddErrors(createResult);
            return Page();
        }

        foreach (var role in new[] { RoleNames.Listener, RoleNames.Artist })
        {
            var roleResult = await _userManager.AddToRoleAsync(user, role);
            if (!roleResult.Succeeded)
            {
                AddErrors(roleResult);
                await transaction.RollbackAsync();
                return Page();
            }
        }

        var profileResult = await _artists.CreatePendingProfileAsync(user.Id, Input.StageName);
        if (!profileResult.Ok)
        {
            ModelState.AddModelError("Input.StageName", profileResult.Message!);
            await transaction.RollbackAsync();
            return Page();
        }

        await transaction.CommitAsync();
        _logger.LogInformation("Created a new pending artist account with user ID {UserId}.", user.Id);
        var sender = HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>();
        await ConfirmationMail.SendAsync(_userManager, sender, Url, Request.Scheme, user);
        return RedirectToPage("./RegisterConfirmation");
    }

    private void PopulateColleges() => Colleges = IskolarTunes.Models.Colleges.ArtistRegistrationChoices
        .Select(college => new SelectListItem(college, college))
        .Prepend(new SelectListItem("Select your college or department", string.Empty))
        .ToArray();

    private async Task LoadExternalLoginsAsync() =>
        ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

    private void AddErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);
    }
}

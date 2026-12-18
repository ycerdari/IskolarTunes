using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IskolarTunes.Areas.Identity.Pages.Account;

[Authorize(Policy = "AnyArtist")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ArtistPendingModel : PageModel
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ArtistAccountService _artists;

    public ArtistPendingModel(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ArtistAccountService artists)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _artists = artists;
    }

    [BindProperty]
    public ArtistEvidence Input { get; set; } = new();

    [BindProperty]
    public Guid? SubmissionId { get; set; }

    public bool IsRejected { get; private set; }
    public bool IsDeactivated { get; private set; }
    public string? ReviewNote { get; private set; }

    public Task<IActionResult> OnGetAsync() => LoadAsync(true);

    private async Task<IActionResult> LoadAsync(bool prefill)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var profile = await _artists.GetApplicationAsync(user.Id);
        if (profile?.Status == ArtistStatus.Approved) return LocalRedirect("/studio");
        if (profile?.Status is ArtistStatus.Pending or ArtistStatus.Rejected or ArtistStatus.Deactivated)
        {
            IsRejected = profile.Status == ArtistStatus.Rejected;
            IsDeactivated = profile.Status == ArtistStatus.Deactivated;
            ReviewNote = profile.ReviewNote;
            SubmissionId = profile.SubmissionId;
            if (prefill)
            {
                Input.SampleUrl = profile.SampleUrl;
                Input.Contribution = profile.Contribution;
            }
            return Page();
        }

        await _signInManager.SignOutAsync();
        return RedirectToPage("./ArtistLogin");
    }

    public async Task<IActionResult> OnPostReapplyAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();
        Input.ValidateEvidence(ModelState);
        if (!ModelState.IsValid) return await LoadAsync(false);
        if (!await _artists.ReapplyAsync(user.Id, SubmissionId, Input))
            return StatusCode(StatusCodes.Status409Conflict);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostReactivateAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        if (await _artists.GetStatusAsync(user.Id) != ArtistStatus.Deactivated)
            return RedirectToPage();
        if (!await _artists.ReactivateAsync(user.Id))
            return StatusCode(StatusCodes.Status409Conflict);

        return LocalRedirect("/studio");
    }
}

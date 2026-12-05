using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IskolarTunes.Areas.Identity.Pages.Account;

[Authorize(Policy = "AnyArtist")]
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

    public bool IsRejected { get; private set; }
    public bool IsDeactivated { get; private set; }
    public string? ReviewNote { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var status = await _artists.GetStatusAsync(user.Id);
        if (status == ArtistStatus.Approved)
            return LocalRedirect("/studio");
        if (status == ArtistStatus.Pending)
            return Page();
        if (status == ArtistStatus.Rejected)
        {
            IsRejected = true;
            ReviewNote = await _artists.GetReviewNoteAsync(user.Id);
            return Page();
        }
        if (status == ArtistStatus.Deactivated)
        {
            IsDeactivated = true;
            return Page();
        }

        await _signInManager.SignOutAsync();
        return RedirectToPage("./ArtistLogin");
    }
    public async Task<IActionResult> OnPostReapplyAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();
        await _artists.ReapplyAsync(user.Id);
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

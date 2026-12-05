using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("profile")]
public sealed class ProfileController(ApplicationDbContext db, FollowService follows) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();

        var name = await db.Users.Where(user => user.Id == userId)
            .Select(user => user.FullName).SingleOrDefaultAsync(cancellationToken);
        if (name == null) return NotFound();

        const int pageSize = 60;
        var following = follows.Following(userId);
        var count = await following.CountAsync(cancellationToken);
        var lastPage = count == 0 ? 1 : (count - 1) / pageSize + 1;
        page = Math.Clamp(page, 1, lastPage);
        var artists = await following.OrderBy(follow => follow.ArtistProfile.StageName)
            .ThenBy(follow => follow.ArtistProfileId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(follow => new FollowedArtistLink(follow.ArtistProfile.UserId, follow.ArtistProfile.StageName))
            .ToListAsync(cancellationToken);
        return View(new FollowingProfileViewModel(name, count, artists, page, page < lastPage));
    }
}

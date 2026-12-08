using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IskolarTunes.ViewComponents;

public sealed class HeaderCountsViewComponent(ApplicationDbContext db, UserSettingsService settings) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var favorites = 0;
        var unread = 0;
        if (userId is not null)
        {
            var allowExplicit = await settings.AllowsExplicitAsync(userId);
            favorites = await db.Tracks.AsNoTracking().PublicTracks(allowExplicit)
                .CountAsync(track => track.Likes.Any(like => like.UserId == userId));
            unread = await db.Notifications.AsNoTracking()
                .CountAsync(note => note.UserId == userId && !note.IsRead && !note.IsDeleted);
        }

        return View((favorites, unread));
    }
}

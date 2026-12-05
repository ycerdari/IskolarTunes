using System.Security.Claims;
using IskolarTunes.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.ViewComponents;

public sealed class HeaderCountsViewComponent(ApplicationDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var favorites = 0;
        var unread = 0;
        if (userId is not null)
        {
            favorites = await db.Tracks.AsNoTracking().PublicTracks()
                .CountAsync(track => track.Likes.Any(like => like.UserId == userId));
            unread = await db.Notifications.AsNoTracking()
                .CountAsync(note => note.UserId == userId && !note.IsRead && !note.IsDeleted);
        }

        return View((favorites, unread));
    }
}

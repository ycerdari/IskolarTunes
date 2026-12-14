using IskolarTunes.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IskolarTunes.ViewComponents;

public sealed class HeaderCountsViewComponent(ApplicationDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var unread = userId is null ? 0 : await db.Notifications.AsNoTracking()
            .CountAsync(note => note.UserId == userId && !note.IsRead && !note.IsDeleted);

        return View(unread);
    }
}

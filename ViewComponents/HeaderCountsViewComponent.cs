using IskolarTunes.Services;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace IskolarTunes.ViewComponents;

public sealed class HeaderCountsViewComponent(NotificationInboxService inbox) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var unread = userId is null ? 0 : await inbox.UnreadCountAsync(userId);

        return View(unread);
    }
}

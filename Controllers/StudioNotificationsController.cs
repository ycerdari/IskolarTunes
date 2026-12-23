using System.Security.Claims;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IskolarTunes.Controllers;

[Authorize(Policy = "AnyArtist")]
[Route("studio/notifications")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StudioNotificationsController(NotificationInboxService inbox) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? tab, int page = 1)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } userId) return Challenge();
        return View(await inbox.PageAsync(userId, tab, page, InboxScope.Studio));
    }

    [HttpPost("update"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(string command, string? tab, int page = 1, int id = 0)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } userId) return Challenge();
        if (!ModelState.IsValid || (command != "all" && id <= 0)) return BadRequest();

        switch (command)
        {
            case "all":
                await inbox.MarkAllAsync(userId, InboxScope.Studio);
                break;
            case "read":
            case "unread":
                if (await inbox.MarkAsync(userId, id, command == "read", InboxScope.Studio) == null)
                    return NotFound();
                break;
            case "remove":
                if (await inbox.RemoveAsync(userId, id, InboxScope.Studio) == 0) return NotFound();
                break;
            case "follow":
                var result = await inbox.FollowBackAsync(userId, id, InboxScope.Studio);
                TempData["StudioNotice"] = result.Ok ? "Following artist." : result.Error;
                break;
            default:
                return BadRequest();
        }

        return LocalRedirect(Url.PagedAction(nameof(Index), page, new { tab }));
    }
}

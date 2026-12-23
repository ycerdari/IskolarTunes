using System.Security.Claims;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("notifications")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(NotificationInboxService inbox) : Controller
{
    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? tab, int page = 1)
    {
        if (UserId is not { } userId) return Challenge();
        var model = await inbox.PageAsync(userId, tab, page);
        return Request.Headers["X-Notification-Panel"] == "1" ? PartialView("_Panel", model) : View(model);
    }

    [HttpGet("count")]
    public async Task<IActionResult> Count()
    {
        if (UserId is not { } userId) return Challenge();
        return await Updated(userId);
    }

    [HttpPost("read"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Read(int id, bool read = true, bool open = false)
    {
        if (UserId is not { } userId) return Challenge();
        if (!ModelState.IsValid || id <= 0) return BadRequest();
        var note = await inbox.MarkAsync(userId, id, open || read);
        if (note == null) return Unavailable();
        var target = open ? await inbox.GetTargetAsync(note) : null;
        return await Updated(userId, target);
    }

    [HttpPost("readall"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ReadAll()
    {
        if (UserId is not { } userId) return Challenge();
        await inbox.MarkAllAsync(userId);
        return await Updated(userId);
    }

    [HttpPost("remove"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int id)
    {
        if (UserId is not { } userId) return Challenge();
        if (await inbox.RemoveAsync(userId, id) == 0) return Unavailable();
        return await Updated(userId);
    }

    [HttpPost("followback"), ValidateAntiForgeryToken]
    public async Task<IActionResult> FollowBack(int id)
    {
        if (UserId is not { } userId) return Challenge();
        var result = await inbox.FollowBackAsync(userId, id);
        if (!result.Ok)
            return StatusCode(result.Missing ? 404 : 400, new { ok = false, message = result.Error, data = (object?)null });
        return await Updated(userId);
    }

    private NotFoundObjectResult Unavailable() => NotFound(new { ok = false, message = "Notification unavailable.", data = (object?)null });

    private async Task<JsonResult> Updated(string userId, InboxTarget? target = null)
    {
        var url = target?.Kind switch
        {
            NotificationTargetType.Track when target.ReleaseId is int releaseId =>
                Url.Action("Release", "Collections", new { id = releaseId }),
            NotificationTargetType.Track or NotificationTargetType.Artist => Url.Action("Details", "Artists", new { id = target.ArtistUserId }),
            NotificationTargetType.Dedication => Url.Action("Details", "Dedications", new { id = target.Id }),
            _ => null
        };
        return Json(new { ok = true, message = "", data = new
        {
            unreadCount = await inbox.UnreadCountAsync(userId),
            target = target == null ? null : new { kind = target.Kind.ToString().ToLowerInvariant(), url,
                target.Id, target.Title, target.Artist, target.College, target.Duration, target.Genre, target.HasCover, target.Liked, target.Likes }
        }});
    }
}

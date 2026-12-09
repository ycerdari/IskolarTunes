using System.Security.Claims;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("profile")]
public sealed class ProfileController(ListenerProfileService profiles) : Controller
{
    [HttpGet("")]
    [HttpGet("{id}")]
    public async Task<IActionResult> Index(string? id, int page = 1, CancellationToken cancellationToken = default)
    {
        var viewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(viewerId)) return Challenge();

        var targetId = string.IsNullOrWhiteSpace(id) ? viewerId : id.Trim();
        if (targetId.Length > 450) return NotFound();

        // Artists have their own page.
        if (targetId != viewerId && await profiles.IsApprovedArtistAsync(targetId, cancellationToken))
            return RedirectToAction("Details", "Artists", new { id = targetId });

        var model = await profiles.GetAsync(targetId, viewerId, page, cancellationToken);
        return model == null ? NotFound() : View(model);
    }

    [HttpGet("photo/{id}")]
    public async Task<IActionResult> Photo(string id, [FromServices] ListenerPhotoService photos,
        CancellationToken cancellationToken = default)
    {
        var viewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(viewerId)) return Challenge();
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        var path = await photos.GetVisiblePathAsync(id, viewerId, cancellationToken);
        return path is null ? NotFound() : PhysicalFile(path, "image/png");
    }

    [HttpPost("photo"), ValidateAntiForgeryToken]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public async Task<IActionResult> SavePhoto(IFormFile? photo, [FromServices] ListenerPhotoService photos,
        CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Challenge();
        var error = await photos.SaveAsync(userId, photo, cancellationToken);
        return PhotoResult(error, "Profile picture updated.", userId, hasPhoto: true);
    }

    [HttpPost("photo/remove"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RemovePhoto([FromServices] ListenerPhotoService photos,
        CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Challenge();
        var error = await photos.RemoveAsync(userId, cancellationToken);
        return PhotoResult(error, "Profile picture removed.", userId, hasPhoto: false);
    }

    private IActionResult PhotoResult(string? error, string message, string userId, bool hasPhoto)
    {
        if (Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            return new JsonResult(new
            {
                ok = error is null,
                message = error ?? message,
                data = error is null ? new
                {
                    hasPhoto,
                    photoUrl = hasPhoto ? Url.Action(nameof(Photo), "Profile",
                        new { area = "", id = userId, v = Guid.NewGuid().ToString("N") }) : null
                } : null
            }) { StatusCode = error is null ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest };
        }

        TempData[error is null ? "ListenerPhotoSuccess" : "ListenerPhotoError"] = error ?? message;
        return RedirectToAction("Index", "Settings", null, "account");
    }
}

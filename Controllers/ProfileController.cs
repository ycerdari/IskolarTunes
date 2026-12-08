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
}
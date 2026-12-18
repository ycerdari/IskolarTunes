using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TrackPickerController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    [HttpGet("track-picker/songs")]
    public async Task<IActionResult> Songs(string scope, int? playlistId = null, string? search = null,
        int page = 1, CancellationToken ct = default)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not string user) return Challenge();
        if (!ModelState.IsValid || scope is not ("playlist" or "report" or "dedication" or "capsule" or "audition")
            || page is < 1 or > 1000000 || search?.Length > 100) return BadRequest();
        if (scope == "playlist" && (playlistId is not > 0 ||
            !await db.EditableBy(user).AnyAsync(p => p.Id == playlistId, ct))) return NotFound();
        if (scope == "audition" && !User.IsInRole(RoleNames.Artist)) return Forbid();

        var eligible = TrackPicker.Eligible(db, await settings.AllowsExplicitAsync(user, ct), scope, user, playlistId);
        var results = await TrackPicker.PageAsync(eligible, search, page, ct: ct);
        return Json(new { tracks = results.Take(TrackPicker.PageSize), more = results.Count > TrackPicker.PageSize });
    }
}

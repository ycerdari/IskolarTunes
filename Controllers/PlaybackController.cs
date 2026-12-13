using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("playback")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlaybackController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    [HttpGet("tracks")]
    public async Task<IActionResult> Tracks([FromQuery] int[] ids, CancellationToken ct)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user == null) return Challenge();
        if (!ModelState.IsValid || ids.Length is < 1 or > 60) return BadRequest();
        var allowed = await settings.AllowsExplicitAsync(user, ct);
        var tracks = await db.Tracks.AsNoTracking().ViewableTracks(allowed, user)
            .Where(t => ids.Contains(t.Id) && (t.ReleaseId == null || t.Release!.AdminDeletedAt == null))
            .Select(t => new
            {
                t.Id, t.Title, artist = t.Uploader!.ArtistProfile!.StageName, artistId = t.UploaderId,
                t.College, t.Genre, duration = t.DurationSeconds, hasCover = t.CoverImagePath != null,
                liked = t.Likes.Any(l => l.UserId == user), likes = t.Likes.Count(),
                t.FeaturedArtists, t.ReleaseId, album = t.Release == null ? null : t.Release.Title,
                t.FileFormat, isPublic = t.Visibility == TrackVisibility.Public
            }).ToListAsync(ct);
        return Json(new { ok = true, message = "", data = tracks });
    }

    [HttpGet("next")]
    public async Task<IActionResult> Next(int id, [FromQuery] int[] exclude, CancellationToken ct)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user == null) return Challenge();
        if (!ModelState.IsValid || exclude.Length > 60) return BadRequest();
        var eligible = db.Tracks.AsNoTracking().PublicTracks(await settings.AllowsExplicitAsync(user, ct));
        var genre = await eligible.Where(t => t.Id == id).Select(t => t.Genre).FirstOrDefaultAsync(ct);
        var result = await eligible.Where(t => t.Id != id && !exclude.Contains(t.Id))
            .OrderByDescending(t => genre != null && t.Genre == genre)
            .ThenBy(t => t.PlayCount).ThenByDescending(t => t.UploadedAt).ThenBy(t => t.Id)
            .Take(10).Select(t => new
            {
                t.Id, t.Title, artist = t.Uploader!.ArtistProfile!.StageName,
                t.College, t.Genre, duration = t.DurationSeconds, hasCover = t.CoverImagePath != null,
                liked = t.Likes.Any(l => l.UserId == user)
            }).ToListAsync(ct);
        return Json(new { ok = true, message = "", data = result });
    }
}

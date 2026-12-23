using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize, MusicNavigation]
[Route("library/history")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ListeningHistoryController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q = null, int days = 0, int page = 1, CancellationToken ct = default)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user == null) return Challenge();
        if (!ModelState.IsValid || page is < 1 or > 1000000 || q?.Length > 100 || days is not (0 or 1 or 7 or 30 or 365))
            return BadRequest();

        var now = DateTime.UtcNow;
        var visible = db.Tracks.AsNoTracking().PublicTracks(await settings.AllowsExplicitAsync(user, ct));
        var plays = db.TrackPlays.AsNoTracking()
            .Where(p => p.UserId == user && visible.Any(t => t.Id == p.TrackId));
        if (days > 0)
        {
            var start = now.AddDays(-days);
            plays = plays.Where(p => p.PlayedAt >= start);
        }
        var query = q?.Trim() ?? "";
        if (query.Length > 0)
            plays = plays.Where(p => p.Track!.Title.Contains(query)
                || p.Track.Uploader!.ArtistProfile!.StageName.Contains(query)
                || (p.Track.Genre != null && p.Track.Genre.Contains(query)));

        var count = await plays.CountAsync(ct);
        var tracks = await plays.Select(p => p.TrackId).Distinct().CountAsync(ct);
        var artists = await plays.Select(p => p.Track!.UploaderId).Distinct().CountAsync(ct);
        var entries = await plays.OrderByDescending(p => p.PlayedAt).ThenByDescending(p => p.Id)
            .Skip((page - 1) * 50).Take(50)
            .Select(p => new ListeningEntry(p.Id, p.PlayedAt, new SearchTrackResultViewModel
            {
                Id = p.TrackId, Title = p.Track!.Title, ArtistId = p.Track.UploaderId,
                ArtistName = p.Track.Uploader!.ArtistProfile!.StageName, Genre = p.Track.Genre,
                College = p.Track.College, DurationSeconds = p.Track.DurationSeconds,
                HasCover = p.Track.CoverImagePath != null, LikeCount = p.Track.Likes.Count(),
                LikedByMe = p.Track.Likes.Any(l => l.UserId == user)
            })).ToListAsync(ct);
        return View("~/Views/Library/History.cshtml", new ListeningHistoryViewModel(
            entries, query, days, page, count, tracks, artists, now.AddHours(-1)));
    }

    // RecordPlay relies on the last hour for throttling and duplicate prevention.
    private IQueryable<Models.TrackPlay> Removable(string user)
    {
        var cutoff = DateTime.UtcNow.AddHours(-1);
        return db.TrackPlays.Where(p => p.UserId == user && p.PlayedAt < cutoff);
    }

    [HttpPost("remove/{id:int}")]
    public async Task<IActionResult> Remove(int id, CancellationToken ct,
        [FromForm] string? q = null, [FromForm] int days = 0, [FromForm] int page = 1, [FromForm] bool lastOnPage = false)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user == null) return Challenge();
        if (!ModelState.IsValid || page is < 1 or > 1000000 || q?.Length > 100 || days is not (0 or 1 or 7 or 30 or 365))
            return BadRequest();
        var removed = await Removable(user).Where(p => p.Id == id).ExecuteDeleteAsync(ct);
        TempData["HistoryNotice"] = removed == 1 ? "Play removed." : "This play cannot be removed.";
        if (removed == 1 && lastOnPage && page > 1) page--;
        return LocalRedirect(Url.PagedAction(nameof(Index), page, new { q, days }));
    }

    [HttpPost("clear")]
    public async Task<IActionResult> Clear([FromForm] bool confirm, CancellationToken ct)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user == null) return Challenge();
        if (!ModelState.IsValid || !confirm) return BadRequest();
        var removed = await Removable(user).ExecuteDeleteAsync(ct);
        TempData["HistoryNotice"] = $"Removed {removed} plays older than one hour.";
        return RedirectToAction(nameof(Index));
    }
}

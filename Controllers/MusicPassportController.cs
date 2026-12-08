using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("music-passport")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MusicPassportController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();

        var discoveries = await MusicPassport.Discoveries(db, userId).ToListAsync(cancellationToken);
        var stops = new List<PassportStop>();
        foreach (var stamp in MusicPassport.BuildStamps(discoveries))
        {
            var college = stamp.College;
            // Prefer a song not yet recorded by this listener; then lower exposure.
            var suggestion = await db.Tracks.AsNoTracking().PublicTracks()
                .Where(t => t.College == college && t.UploaderId != userId)
                .OrderBy(t => t.Plays.Any(p => p.UserId == userId))
                .ThenBy(t => t.PlayCount).ThenByDescending(t => t.UploadedAt).ThenBy(t => t.Id)
                .Select(t => new PassportSuggestion(t.Id, t.Title, t.Uploader!.ArtistProfile!.StageName,
                    t.College, t.Genre, t.DurationSeconds, t.CoverImagePath != null && t.CoverImagePath != ""))
                .FirstOrDefaultAsync(cancellationToken);
            stops.Add(new PassportStop(stamp, suggestion));
        }

        var prefs = await settings.GetAllAsync(userId);
        return View(new MusicPassportViewModel(stops,
            discoveries.Select(x => x.ArtistId).Distinct(StringComparer.Ordinal).Count(), prefs["priv"] == "1"));
    }
}

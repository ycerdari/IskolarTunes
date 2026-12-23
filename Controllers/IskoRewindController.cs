using System.Globalization;
using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("isko-rewind")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IskoRewindController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? from, string? to, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();
        var now = DateTime.UtcNow;
        var today = TimeHelper.ToManila(now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var prefs = await settings.GetAllAsync(userId);
        if (!IskoRewind.TryPeriod(from, to, now, out var period))
            return View(new IskoRewindViewModel(period, IskoRewind.Summarize(Array.Empty<RewindTrack>()),
                Array.Empty<RewindChapter>(), prefs["priv"] == "1", today, from ?? "", to ?? "",
                "Choose both dates in order, no later than today (Philippine time), or clear the filter."));

        var allowExplicit = await settings.AllowsExplicitAsync(userId, cancellationToken);
        var tracks = await IskoRewind.TrackSummaries(db, userId, period, allowExplicit).ToListAsync(cancellationToken);
        // These calendar chapters are not official academic semesters. Translate UTC to Manila before grouping.
        var chapterRows = await IskoRewind.EligiblePlays(db, userId, period, allowExplicit)
            .GroupBy(p => new { Year = p.PlayedAt.AddHours(8).Year, Half = p.PlayedAt.AddHours(8).Month <= 6 ? 1 : 2 })
            .Select(g => new { g.Key.Year, g.Key.Half, Plays = g.LongCount() })
            .OrderByDescending(g => g.Year).ThenByDescending(g => g.Half).Take(12)
            .ToListAsync(cancellationToken);
        var chapters = chapterRows.Select(c => new RewindChapter(c.Year, c.Half, c.Plays)).ToArray();
        return View(new IskoRewindViewModel(period, IskoRewind.Summarize(tracks), chapters,
            prefs["priv"] == "1", today, from ?? "", to ?? "", null));
    }
}

using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("semester-soundtrack")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SemesterSoundtrackController(ApplicationDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? activity, int? minutes, string? college, bool allowFallback = false,
        CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();
        var choice = SemesterSoundtrack.FindActivity(activity ?? "coding");
        int duration = minutes ?? 30;
        var empty = new SemesterMix(Array.Empty<SemesterTrack>(), 0, 0);
        if (!ModelState.IsValid || choice is null || !SemesterSoundtrack.ValidDuration(duration) ||
            (!string.IsNullOrEmpty(college) && !Colleges.Filters.Contains(college)))
            return View(new SemesterSoundtrackViewModel(SemesterSoundtrack.Activities[0], 30, null,
                false, false, empty, "Choose a listed activity, duration and college."));
        if (activity is null && minutes is null && string.IsNullOrEmpty(college) && !allowFallback)
            return View(new SemesterSoundtrackViewModel(choice, duration, null, false, false, empty, null));

        var eligible = SemesterSoundtrack.Eligible(db.Tracks.AsNoTracking(), duration * 60);
        if (!string.IsNullOrEmpty(college)) eligible = eligible.Where(t => t.College == college);
        var matched = SemesterSoundtrack.MatchGenres(eligible, choice.Genres);
        var candidates = await Project(matched, userId).ToListAsync(cancellationToken);
        // Exclude all matching songs from the fallback pool (not just the selected ones).
        var other = allowFallback
            ? await Project(eligible.Where(t => !matched.Any(m => m.Id == t.Id)), userId).ToListAsync(cancellationToken)
            : new List<SemesterTrack>();
        var mix = SemesterSoundtrack.Build(candidates, other, duration, allowFallback);
        return View(new SemesterSoundtrackViewModel(choice, duration, college, allowFallback, true, mix, null));
    }

    private static IQueryable<SemesterTrack> Project(IQueryable<Track> tracks, string userId) => tracks
        .OrderBy(t => t.PlayCount).ThenByDescending(t => t.DurationSeconds).ThenBy(t => t.Id)
        .Take(SemesterSoundtrack.CandidateLimit)
        .Select(t => new SemesterTrack(t.Id, t.Title, t.UploaderId, t.Uploader!.ArtistProfile!.StageName,
            t.College, t.DurationSeconds, t.Genre, t.CoverImagePath != null, t.PlayCount,
            t.Likes.Any(l => l.UserId == userId), t.Likes.Count()));
}

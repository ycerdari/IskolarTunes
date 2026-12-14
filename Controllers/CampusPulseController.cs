using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize, MusicNavigation]
[Route("campus-pulse")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CampusPulseController(ApplicationDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var day = CampusPulse.Day(DateTime.UtcNow);
        var today = db.CampusPulseVotes.AsNoTracking().Where(v => v.ManilaDay == day && v.User != null
            && v.User.AdminSuspendedAt == null && v.User.AdminArchivedAt == null);
        var mine = await today.Where(v => v.UserId == userId).Select(v => v.VibeCode)
            .SingleOrDefaultAsync(cancellationToken);
        var counts = await today.GroupBy(v => v.VibeCode).Select(g => new PulseTally(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
        var shares = CampusPulse.Publish(counts);
        var genres = CampusPulse.MixGenres(shares);
        var available = db.Tracks.AsNoTracking().PublicTracks().Where(t => !t.IsExplicit);
        var ids = Array.Empty<int>();
        if (genres.Length > 0)
        {
            var matching = available.Where(t => (t.Genre != null && genres.Contains(t.Genre)) ||
                t.TrackGenres.Any(g => genres.Contains(g.CustomName ?? g.Genre.Name)));
            ids = (await FairRotation.PickAsync(matching, day.ToDateTime(TimeOnly.MinValue), cancellationToken))
                .Take(CampusPulse.MixLimit).ToArray();
        }
        var isCommunityMix = ids.Length > 0;
        if (!isCommunityMix)
            ids = (await FairRotation.PickAsync(available, day.ToDateTime(TimeOnly.MinValue), cancellationToken))
                .Take(CampusPulse.MixLimit).ToArray();
        var tracks = await available.Where(t => ids.Contains(t.Id))
            .Include(t => t.Uploader!).ThenInclude(u => u.ArtistProfile).ToListAsync(cancellationToken);
        var byId = tracks.ToDictionary(t => t.Id);
        return View(new CampusPulseViewModel
        {
            Day = day, MyVibe = mine, Shares = shares,
            Tracks = ids.Where(byId.ContainsKey).Select(id => byId[id]).ToArray(), IsCommunityMix = isCommunityMix
        });
    }

    [HttpPost("vote")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Vote(string? vibe, CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        if (!ModelState.IsValid || CampusPulse.Find(vibe) == null) return BadRequest("Choose a listed music vibe.");
        if (!await db.Users.AnyAsync(u => u.Id == userId, cancellationToken)) return Forbid();
        var day = CampusPulse.Day(DateTime.UtcNow);
        var vote = await db.CampusPulseVotes.FindAsync(new object[] { userId }, cancellationToken);
        if (vote == null)
        {
            vote = new CampusPulseVote { UserId = userId };
            db.CampusPulseVotes.Add(vote);
        }
        vote.ManilaDay = day;
        vote.VibeCode = vibe!;
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        {
            TempData["PulseNotice"] = "Your selection changed in another request. Please check it and try again.";
            return RedirectToAction(nameof(Index));
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // A concurrent first vote won the unique account key. Refresh and allow retry.
            TempData["PulseNotice"] = "Your selection changed in another request. Please check it and try again.";
            return RedirectToAction(nameof(Index));
        }
        await PurgeExpired(day, cancellationToken);
        TempData["PulseNotice"] = "Your music vibe was saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("withdraw")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        await db.CampusPulseVotes.Where(v => v.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await PurgeExpired(CampusPulse.Day(DateTime.UtcNow), cancellationToken);
        TempData["PulseNotice"] = "Your music vibe was withdrawn.";
        return RedirectToAction(nameof(Index));
    }

    // Old days are never counted. Purge stale rows opportunistically when someone participates.
    private Task<int> PurgeExpired(DateOnly day, CancellationToken cancellationToken) =>
        db.CampusPulseVotes.Where(v => v.ManilaDay < day).ExecuteDeleteAsync(cancellationToken);
}

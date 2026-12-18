using System.Data;
using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("behind-the-himig")]
public sealed class BehindTheHimigController(ApplicationDbContext db) : Controller
{
    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
    private IQueryable<Track> EligibleTracks() => db.Tracks.PublicTracks().Where(t => !t.IsExplicit);
    private IQueryable<SongStoryChapter> PublicChapters()
    {
        var eligible = EligibleTracks();
        return db.SongStoryChapters.Where(c => c.Status == SongStoryStatus.Approved
            && c.StartSeconds >= 0 && c.StartSeconds < c.Track.DurationSeconds
            && eligible.Any(t => t.Id == c.TrackId));
    }
    private IQueryable<Track> OwnTracks() => db.Tracks.Where(t => t.UploaderId == UserId);

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var chapters = PublicChapters();
        var tracks = await EligibleTracks().AsNoTracking().Include(t => t.Uploader).ThenInclude(u => u!.ArtistProfile)
            .Where(t => chapters.Any(c => c.TrackId == t.Id))
            .OrderByDescending(t => t.UploadedAt).ThenBy(t => t.Id).Take(60).ToListAsync();
        return View(tracks);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var track = await EligibleTracks().AsNoTracking().Include(t => t.Uploader).ThenInclude(u => u!.ArtistProfile)
            .SingleOrDefaultAsync(t => t.Id == id);
        if (track == null) return NotFound();
        var chapters = await PublicChapters().AsNoTracking().Where(c => c.TrackId == id)
            .OrderBy(c => c.StartSeconds).ToListAsync();
        if (chapters.Count == 0) return NotFound();
        return View(new SongStoryTrackViewModel(track, chapters));
    }

    [Authorize(Policy = "ApprovedArtist")]
    [HttpGet("manage/{id:int}")]
    public async Task<IActionResult> Manage(int id)
    {
        var track = await OwnTracks().AsNoTracking().SingleOrDefaultAsync(t => t.Id == id);
        if (track == null) return NotFound();
        var chapters = await db.SongStoryChapters.AsNoTracking().Where(c => c.TrackId == id)
            .OrderBy(c => c.StartSeconds).ToListAsync();
        return View(new SongStoryTrackViewModel(track, chapters));
    }

    [Authorize(Policy = "ApprovedArtist")]
    [HttpPost("manage/{id:int}/add"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int id, SongStoryInput input)
    {
        // A serializable transaction and unique index protect chapter limits and timestamps.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var track = await OwnTracks().SingleOrDefaultAsync(t => t.Id == id);
        if (track == null) return NotFound();
        var title = input.Title?.Trim() ?? "";
        var body = input.Body?.Trim() ?? "";
        if (!ModelState.IsValid || title.Length == 0 || body.Length == 0 ||
            !SongStoryRules.ValidTimestamp(input.StartSeconds, track.DurationSeconds))
        {
            TempData["StoryError"] = "Enter a title, original story and timestamp within the track duration.";
            return RedirectToAction(nameof(Manage), new { id });
        }
        var existing = db.SongStoryChapters.Where(c => c.TrackId == id);
        if (await existing.CountAsync() >= SongStoryRules.MaxChapters || await existing.AnyAsync(c => c.StartSeconds == input.StartSeconds))
        {
            TempData["StoryError"] = "A track can have up to 20 chapters, each with a different timestamp.";
            return RedirectToAction(nameof(Manage), new { id });
        }
        db.SongStoryChapters.Add(new SongStoryChapter { TrackId = id, StartSeconds = input.StartSeconds,
            Title = title, Body = body, Status = SongStoryStatus.Pending });
        try { await db.SaveChangesAsync(); await transaction.CommitAsync(); }
        catch (DbUpdateException) { TempData["StoryError"] = "The chapter could not be saved. Refresh and try again."; return RedirectToAction(nameof(Manage), new { id }); }
        TempData["StorySuccess"] = "Chapter submitted for administrator review.";
        return RedirectToAction(nameof(Manage), new { id });
    }

    [Authorize(Policy = "ApprovedArtist")]
    [HttpPost("manage/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, int chapterId)
    {
        var chapter = await db.SongStoryChapters.SingleOrDefaultAsync(c => c.Id == chapterId && c.TrackId == id && c.Track.UploaderId == UserId);
        if (chapter == null) return NotFound();
        db.SongStoryChapters.Remove(chapter);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { TempData["StoryError"] = "The chapter changed. Please review the current list."; }
        return RedirectToAction(nameof(Manage), new { id });
    }

    [Authorize(Roles = RoleNames.Admin)]
    [HttpGet("review")]
    public async Task<IActionResult> Review(bool approved = false, int pageNumber = 1)
    {
        pageNumber = Math.Clamp(pageNumber, 1, 100000);
        var query = db.SongStoryChapters.AsNoTracking().Where(c => c.Status == (approved ? SongStoryStatus.Approved : SongStoryStatus.Pending));
        var chapters = await query.Include(c => c.Track).ThenInclude(t => t.Uploader).ThenInclude(u => u!.ArtistProfile)
            .OrderBy(c => c.Id).Skip((pageNumber - 1) * 50).Take(51).ToListAsync();
        ViewData["Approved"] = approved;
        ViewData["Page"] = pageNumber;
        ViewData["HasMore"] = chapters.Count > 50;
        if (chapters.Count > 50) chapters.RemoveAt(50);
        return View(chapters);
    }

    [Authorize(Roles = RoleNames.Admin)]
    [HttpPost("review/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(int id, bool approve)
    {
        var chapter = await db.SongStoryChapters.Include(c => c.Track).SingleOrDefaultAsync(c => c.Id == id);
        if (chapter == null) return NotFound();
        if (approve && (chapter.Status != SongStoryStatus.Pending ||
            !SongStoryRules.ValidTimestamp(chapter.StartSeconds, chapter.Track.DurationSeconds))) return BadRequest();
        if (string.IsNullOrWhiteSpace(UserId)) return Forbid();
        if (!approve && chapter.Status == SongStoryStatus.Rejected) return RedirectToAction(nameof(Review));
        db.RecordAdmin(UserId, approve ? "Story approved" : "Story rejected", "Chapter", id);
        chapter.Status = approve ? SongStoryStatus.Approved : SongStoryStatus.Rejected;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { TempData["StoryError"] = "The chapter changed. Please review again."; }
        return RedirectToAction(nameof(Review));
    }
}

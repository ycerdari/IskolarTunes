using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LyricsController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    private string Listener => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("/playback/lyrics/{id:int}")]
    public async Task<IActionResult> Lines(int id, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().ViewableTracks(await settings.AllowsExplicitAsync(Listener, ct), Listener)
            .FirstOrDefaultAsync(t => t.Id == id, ct);
        if (track == null) return NotFound();
        var sheet = await db.Lyrics.AsNoTracking().SingleOrDefaultAsync(l => l.TrackId == id && l.AudioVersion == track.AudioFilePath, ct);
        var lines = LyricSheet.Parse(sheet?.Text ?? "", track.DurationSeconds);
        return Json(new { ok = true, message = "", data = new { lines } });
    }

    [Authorize(Policy = "ApprovedArtist"), HttpGet("/studio/lyrics/{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id && t.UploaderId == Listener, ct);
        if (track == null) return NotFound();
        var sheet = await db.Lyrics.AsNoTracking().SingleOrDefaultAsync(l => l.TrackId == id, ct);
        ViewBag.Track = track;
        return View(sheet ?? new TrackLyrics { TrackId = id });
    }

    [Authorize(Policy = "ApprovedArtist"), HttpPost("/studio/lyrics/{id:int}")]
    public async Task<IActionResult> Edit(int id, Guid revision, string? lyrics, bool preview, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id && t.UploaderId == Listener, ct);
        if (track == null) return NotFound();
        var sheet = await db.Lyrics.SingleOrDefaultAsync(l => l.TrackId == id, ct);
        if (!ModelState.IsValid || (sheet?.Revision ?? Guid.Empty) != revision)
            return Conflict("Your sheet changed. Reload before saving.");
        if (sheet == null)
        {
            sheet = new TrackLyrics { TrackId = id };
            db.Lyrics.Add(sheet);
        }
        sheet.Text = lyrics?.Trim() ?? "";
        ViewBag.Track = track;
        try { ViewBag.Preview = LyricSheet.Parse(sheet.Text, track.DurationSeconds); }
        catch (FormatException e) { ModelState.AddModelError("", e.Message); return View(sheet); }
        if (preview) return View(sheet);

        sheet.AudioVersion = track.AudioFilePath;
        sheet.Revision = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) when (!ct.IsCancellationRequested)
        {
            return Conflict("Unable to save this version. Copy your edits and reload the sheet.");
        }
        TempData["LyricsSaved"] = "Lyrics saved.";
        return RedirectToAction(nameof(Edit), new { id });
    }
}

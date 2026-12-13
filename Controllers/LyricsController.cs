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

    private IQueryable<Track> Backings(Track track, bool explicitAllowed = true) =>
        db.Tracks.AsNoTracking().PublicTracks(explicitAllowed)
            .Where(t => t.Id != track.Id && t.UploaderId == track.UploaderId && t.DurationSeconds == track.DurationSeconds);

    private async Task Setup(Track track, CancellationToken ct)
    {
        ViewBag.Track = track;
        ViewBag.Backings = await Backings(track).OrderBy(t => t.Id).Take(60)
            .Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(t.Title, t.Id.ToString())).ToListAsync(ct);
    }

    [HttpGet("/playback/lyrics/{id:int}")]
    public async Task<IActionResult> Lines(int id, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().ViewableTracks(await settings.AllowsExplicitAsync(Listener, ct), Listener)
            .FirstOrDefaultAsync(t => t.Id == id, ct);
        if (track == null) return NotFound();
        var sheet = await db.Lyrics.AsNoTracking().SingleOrDefaultAsync(l => l.TrackId == id && l.AudioVersion == track.AudioFilePath, ct);
        var lines = LyricSheet.Parse(sheet?.Text ?? "", track.DurationSeconds);
        int? instrumentalId = null;
        if (sheet?.InstrumentalId is int backing && await Backings(track, await settings.AllowsExplicitAsync(Listener, ct))
            .AnyAsync(t => t.Id == backing && t.AudioFilePath == sheet.InstrumentalVersion, ct))
            instrumentalId = backing;
        return Json(new { ok = true, message = "", data = new { lines, instrumentalId } });
    }

    [HttpGet("/playback/offline/{id:int}")]
    public async Task<IActionResult> Offline(int id, [FromServices] IConfiguration config, CancellationToken ct)
    {
        if (!config.GetValue<bool>("Playback:AllowOffline")) return NotFound();
        var preferences = await settings.GetAllAsync(Listener);
        if (preferences["priv"] == "1") return NotFound();
        var grant = await (from track in db.Tracks.AsNoTracking().PublicTracks(preferences["expl"] == "1")
                           join sheet in db.Lyrics on track.Id equals sheet.TrackId
                           where track.Id == id && sheet.AudioVersion == track.AudioFilePath && sheet.AllowOffline
                           select new { track.Title, sheet.Revision }).SingleOrDefaultAsync(ct);
        if (grant == null) return NotFound();
        return Json(new { ok = true, message = "", data = new {
            grant.Title, grant.Revision, owner = Listener, audio = Url.Action("Audio", "Media", new { id })
        } });
    }

    [Authorize(Policy = "ApprovedArtist"), HttpGet("/studio/lyrics/{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id && t.UploaderId == Listener, ct);
        if (track == null) return NotFound();
        var sheet = await db.Lyrics.AsNoTracking().SingleOrDefaultAsync(l => l.TrackId == id, ct);
        await Setup(track, ct);
        return View(sheet ?? new TrackLyrics { TrackId = id });
    }

    [Authorize(Policy = "ApprovedArtist"), HttpPost("/studio/lyrics/{id:int}")]
    public async Task<IActionResult> Edit(int id, Guid revision, string? lyrics, bool preview, bool allowOffline, int? instrumentalId, CancellationToken ct)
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
        sheet.AllowOffline = allowOffline;
        sheet.Text = lyrics?.Trim() ?? "";
        await Setup(track, ct);
        sheet.InstrumentalId = instrumentalId;
        sheet.InstrumentalVersion = null;
        if (instrumentalId.HasValue)
        {
            var backing = await Backings(track).FirstOrDefaultAsync(t => t.Id == instrumentalId, ct);
            if (backing == null) return NotFound();
            sheet.InstrumentalVersion = backing.AudioFilePath;
        }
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

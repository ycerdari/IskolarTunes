using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TogetherController(ApplicationDbContext db, SharedPlayback playback, ListeningRooms rooms) : Controller
{
    private string Listener => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await db.PlaylistGuests.AsNoTracking()
        .Include(g => g.Playlist).Where(g => g.UserId == Listener)
        .OrderBy(g => g.Playlist.Name).Take(60).ToListAsync(ct));

    private IActionResult Unavailable() => NotFound(new { ok = false, message = "Unavailable. Check access, privacy settings or the room code.", data = (object?)null });
    private IActionResult Success(object data) => Json(new { ok = true, message = "", data });

    [HttpGet]
    public async Task<IActionResult> Bookmark(CancellationToken ct)
    {
        var row = await db.PlaybackBookmarks.AsNoTracking().SingleOrDefaultAsync(b => b.UserId == Listener, ct);
        if (row == null) return Success(new { revision = Guid.Empty });
        var state = await playback.Filter(Listener, SharedPlayback.FromBookmark(row), ct);
        var title = state == null ? null : await db.Tracks.Where(t => t.Id == state.TrackId).Select(t => t.Title).FirstOrDefaultAsync(ct);
        return Success(new { row.Revision, row.UpdatedAt, state, title });
    }

    [HttpPost, RequestSizeLimit(8192)]
    public async Task<IActionResult> Save([FromBody] PlaybackChange? change, CancellationToken ct)
    {
        if (!ModelState.IsValid || change == null || change.State == null) return Unavailable();
        var state = await playback.Filter(Listener, change.State, ct);
        if (state == null) return Unavailable();
        return await Write(change.Revision, state, ct);
    }

    [HttpPost]
    public async Task<IActionResult> Clear([FromBody] Guid revision, CancellationToken ct) =>
        ModelState.IsValid ? await Write(revision, null, ct) : Unavailable();

    private async Task<IActionResult> Write(Guid revision, PlaybackState? state, CancellationToken ct)
    {
        var saved = await playback.Save(Listener, revision, state, ct);
        return saved == null ? Conflict(new { ok = false, message = "Another device changed the saved queue. Refresh before saving.", data = (object?)null })
            : Success(new { revision = saved });
    }

    [HttpPost, RequestSizeLimit(8192)]
    public async Task<IActionResult> Publish([FromBody] PlaybackChange? change, CancellationToken ct)
    {
        if (!ModelState.IsValid || change == null) return Unavailable();
        var state = await playback.Filter(Listener, change.State, ct);
        if (state == null)
        {
            if (change.Code != null) rooms.End(Listener, change.Code);
            return Unavailable();
        }
        var code = rooms.Publish(Listener, change.Code, state);
        return code == null ? Unavailable() : Success(new { code });
    }

    [HttpPost, RequestSizeLimit(1024)]
    public async Task<IActionResult> Follow([FromBody] string? code, CancellationToken ct)
    {
        var room = code?.Length == 32 ? rooms.Read(code) : null;
        if (room == null || room.Host == Listener) return Unavailable();
        var host = await playback.Filter(room.Host, room.State, ct);
        var state = await playback.Filter(Listener, host, ct);
        if (state == null) return Unavailable();
        var age = Math.Max(0, (DateTime.UtcNow - room.Updated).TotalSeconds);
        return Success(new { state, age });
    }

    [HttpPost, RequestSizeLimit(1024)]
    public IActionResult End([FromBody] string? code)
    {
        if (code != null) rooms.End(Listener, code);
        return Success(new { });
    }
}

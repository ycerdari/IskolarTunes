using System.Data;
using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using IskolarTunes.Services;

namespace IskolarTunes.Controllers;

[Authorize, MusicNavigation]
public class PlaylistsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly UserSettingsService _settings;

    public PlaylistsController(ApplicationDbContext context, UserManager<ApplicationUser> userManager,
        UserSettingsService settings)
    {
        _context = context;
        _userManager = userManager;
        _settings = settings;
    }

    [HttpGet]
    public async Task<IActionResult> Choices(int offset = 0)
    {
        var user = _userManager.GetUserId(User);
        if (user == null) return Challenge();
        if (offset < 0) return BadRequest();
        var choices = await _context.EditableBy(user).AsNoTracking()
            .OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(offset).Take(60)
            .Select(p => new { p.Id, p.Name, p.IsPublic }).ToListAsync();
        return Json(new { ok = true, message = "", data = choices });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(256 * 1024)]
    public async Task<IActionResult> SaveTracks([FromBody] PlaylistChange? change,
        [FromServices] PlaylistEditor editor, CancellationToken ct)
    {
        var user = _userManager.GetUserId(User);
        if (user == null) return Challenge();
        if (change == null || !ModelState.IsValid) return BadRequest();
        var result = await editor.SaveAsync(user, change, ct);
        if (result == null) return NotFound(new { ok = false, message = "Check the playlist and song availability.", data = (object?)null });
        if (result.Conflict) return Conflict(new { ok = false, message = "This playlist changed. Refresh before reordering.", data = (object?)null });
        var message = change.Original != null ? "Playlist order saved." : result.Added == 0
            ? "All songs are already in this playlist." : result.Added == 1 ? "Added 1 song." : $"Added {result.Added} songs.";
        return Json(new { ok = true, message, data = result });
    }

    // Keep the old URL working while the dedicated Library page owns the list.
    public IActionResult Index() => RedirectToAction("Index", "Library");

    // READ (one) with its tracks
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null) return NotFound();

        var userId = _userManager.GetUserId(User);
        var allowExplicit = await _settings.AllowsExplicitAsync(userId);

        var playlist = await _context.Playlists.AsNoTracking()
            .Include(p => p.Owner)
                  .ThenInclude(o => o!.ArtistProfile)
            .Include(p => p.PlaylistTracks
                .Where(pt => pt.Track != null
                    && pt.Track.Visibility == TrackVisibility.Public
                    && (allowExplicit || !pt.Track.IsExplicit)
                    && pt.Track.Uploader!.ArtistProfile != null
                    && pt.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)
                .OrderBy(pt => pt.Position).ThenBy(pt => pt.TrackId))
                .ThenInclude(pt => pt.Track!)
                    .ThenInclude(t => t.Uploader!)
                        .ThenInclude(u => u.ArtistProfile)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (playlist == null) return NotFound();

        var canEdit = userId != null && await _context.EditableBy(userId).AnyAsync(p => p.Id == id);
        if (!playlist.IsPublic && !canEdit && !await PlaylistSharing.Invited(_context, playlist.Id, userId)) return NotFound();
        ViewData["CanEditTracks"] = canEdit;

        // Keep membership and visibility in SQL even for large or empty playlists.
        var membership = _context.PlaylistTracks.Where(pt => pt.PlaylistId == playlist.Id);
        var trackIds = _context.Tracks.PublicTracks(allowExplicit)
            .Where(track => membership.Any(pt => pt.TrackId == track.Id)).Select(track => track.Id);

        ViewData["LikeCounts"] = await _context.TrackLikes
            .Where(l => trackIds.Contains(l.TrackId))
            .GroupBy(l => l.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TrackId, x => x.Count);

        ViewData["LikedByMe"] = (await _context.TrackLikes
            .Where(l => trackIds.Contains(l.TrackId) && l.UserId == userId)
            .Select(l => l.TrackId)
            .ToListAsync()).ToHashSet();

        if (canEdit)
        {
            var available = await _context.Tracks
                .PublicTracks(allowExplicit)
                .Where(t => !membership.Any(pt => pt.TrackId == t.Id))
                .OrderBy(t => t.Title)
                .Select(t => new { t.Id, t.Title })
                .ToListAsync();

            ViewData["AvailableTracks"] = new SelectList(available, "Id", "Title");
        }

        return View(playlist);
    }

    // CREATE
    [Authorize]
    public IActionResult Create() => View(new PlaylistFormViewModel());

    [Authorize]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PlaylistFormViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var playlist = new Playlist
        {
            Name = vm.Name,
            Description = vm.Description,
            IsPublic = vm.IsPublic,
            OwnerId = _userManager.GetUserId(User)!
        };

        _context.Playlists.Add(playlist);
        await _context.SaveChangesAsync();

        TempData["Success"] = "Playlist created.";
        return RedirectToAction(nameof(Details), new { id = playlist.Id });
    }

    // UPDATE
    [Authorize]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null) return NotFound();

        var playlist = await _context.Playlists.FindAsync(id);
        if (playlist == null) return NotFound();
        if (!IsOwner(playlist)) return NotFound();

        return View(new PlaylistFormViewModel
        {
            Id = playlist.Id,
            Name = playlist.Name,
            Description = playlist.Description,
            IsPublic = playlist.IsPublic
        });
    }

    [Authorize]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PlaylistFormViewModel vm)
    {
        if (id != vm.Id) return NotFound();

        var playlist = await _context.Playlists.FindAsync(id);
        if (playlist == null) return NotFound();
        if (!IsOwner(playlist)) return NotFound();

        if (!ModelState.IsValid) return View(vm);

        playlist.Name = vm.Name;
        playlist.Description = vm.Description;
        playlist.IsPublic = vm.IsPublic;
        await _context.SaveChangesAsync();

        TempData["Success"] = "Playlist updated.";
        return RedirectToAction(nameof(Details), new { id = playlist.Id });
    }

    // DELETE
    [Authorize]
    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null) return NotFound();

        var playlist = await _context.Playlists
            .Include(p => p.Owner)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (playlist == null) return NotFound();
        if (!IsOwner(playlist)) return NotFound();

        return View(playlist);
    }

    [Authorize]
    [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var playlist = await _context.Playlists.FindAsync(id);
        if (playlist == null) return RedirectToAction(nameof(Index));
        if (!IsOwner(playlist)) return NotFound();

        await _context.FolderItems.Where(item => item.PlaylistId == id).ExecuteDeleteAsync();
        _context.Playlists.Remove(playlist); // PlaylistTracks are removed by cascade
        await _context.SaveChangesAsync();

        TempData["Success"] = "Playlist deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ADD a track to a playlist
    [Authorize]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddTrack(int playlistId, int trackId)
    {
        var currentUserId = _userManager.GetUserId(User);
        if (currentUserId == null || !await _context.EditableBy(currentUserId).AnyAsync(p => p.Id == playlistId))
            return NotFound();

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        // Lock the playlist row so concurrent additions to this playlist cannot choose the same position.
        var locked = await _context.EditableBy(currentUserId)
            .Where(p => p.Id == playlistId)
            .ExecuteUpdateAsync(updates => updates.SetProperty(p => p.Name, p => p.Name));

        if (locked == 0) return NotFound();

        var allowExplicit = await _settings.AllowsExplicitAsync(currentUserId);
        if (!await _context.Tracks.PublicTracks(allowExplicit).AnyAsync(t => t.Id == trackId)) return NotFound();

        var alreadyAdded = await _context.PlaylistTracks
            .AnyAsync(pt => pt.PlaylistId == playlistId && pt.TrackId == trackId);

        if (!alreadyAdded)
        {
            // Reserve positions held by hidden and trashed songs in this locked playlist.
            var maxPosition = await _context.PlaylistTracks.IgnoreQueryFilters()
                .Where(pt => pt.PlaylistId == playlistId)
                .Select(pt => (int?)pt.Position)
                .MaxAsync();

            _context.PlaylistTracks.Add(new PlaylistTrack
            {
                PlaylistId = playlistId,
                TrackId = trackId,
                Position = (maxPosition ?? 0) + 1
            });
            await _context.SaveChangesAsync();
        }

        await transaction.CommitAsync();
        return RedirectToAction(nameof(Details), new { id = playlistId });
    }

    // REMOVE a track from a playlist
    [Authorize]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveTrack(int playlistId, int trackId)
    {
        var user = _userManager.GetUserId(User);
        if (user == null) return Challenge();
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (await _context.EditableBy(user).Where(p => p.Id == playlistId)
            .ExecuteUpdateAsync(updates => updates.SetProperty(p => p.Name, p => p.Name)) != 1)
            return NotFound();
        if (!await _context.Tracks.PublicTracks(await _settings.AllowsExplicitAsync(user)).AnyAsync(t => t.Id == trackId))
            return NotFound();
        await _context.PlaylistTracks.Where(pt => pt.PlaylistId == playlistId && pt.TrackId == trackId).ExecuteDeleteAsync();
        await transaction.CommitAsync();

        return RedirectToAction(nameof(Details), new { id = playlistId });
    }

    private bool IsOwner(Playlist playlist) => playlist.OwnerId == _userManager.GetUserId(User);
}

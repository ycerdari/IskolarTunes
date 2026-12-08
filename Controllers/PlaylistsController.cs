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

[Authorize]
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

    // Keep the old URL working while the dedicated Library page owns the list.
    public IActionResult Index() => RedirectToAction("Index", "Library");

    // READ (one) with its tracks
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null) return NotFound();

        var userId = _userManager.GetUserId(User);
        var allowExplicit = await _settings.AllowsExplicitAsync(userId);

        var playlist = await _context.Playlists
            .Include(p => p.Owner)
                  .ThenInclude(o => o!.ArtistProfile)
            .Include(p => p.PlaylistTracks
                .Where(pt => pt.Track != null
                    && pt.Track.Visibility == TrackVisibility.Public
                    && (allowExplicit || !pt.Track.IsExplicit)
                    && pt.Track.Uploader!.ArtistProfile != null
                    && pt.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)
                .OrderBy(pt => pt.Position))
                .ThenInclude(pt => pt.Track!)
                    .ThenInclude(t => t.Uploader!)
                        .ThenInclude(u => u.ArtistProfile)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (playlist == null) return NotFound();

        if (!playlist.IsPublic && playlist.OwnerId != userId) return NotFound();

        var trackIds = playlist.PlaylistTracks.Select(pt => pt.TrackId).ToList();

        ViewData["LikeCounts"] = await _context.TrackLikes
            .Where(l => trackIds.Contains(l.TrackId))
            .GroupBy(l => l.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TrackId, x => x.Count);

        ViewData["LikedByMe"] = (await _context.TrackLikes
            .Where(l => trackIds.Contains(l.TrackId) && l.UserId == userId)
            .Select(l => l.TrackId)
            .ToListAsync()).ToHashSet();

        if (playlist.OwnerId == userId)
        {
            var existingIds = playlist.PlaylistTracks.Select(pt => pt.TrackId).ToList();
            var available = await _context.Tracks
                .PublicTracks(allowExplicit)
                .Where(t => !existingIds.Contains(t.Id))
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
        if (!await _context.Playlists.AsNoTracking().AnyAsync(p => p.Id == playlistId && p.OwnerId == currentUserId))
            return NotFound();

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        // Lock the playlist row so concurrent additions to this playlist cannot choose the same position.
        var locked = await _context.Playlists
            .Where(p => p.Id == playlistId)
            .ExecuteUpdateAsync(updates => updates.SetProperty(p => p.Name, p => p.Name));

        if (locked == 0) return NotFound();

        var playlist = await _context.Playlists
            .FirstOrDefaultAsync(p => p.Id == playlistId);

        if (playlist == null) return NotFound();
        if (!IsOwner(playlist)) return NotFound();

        var allowExplicit = await _settings.AllowsExplicitAsync(currentUserId);
        if (!await _context.Tracks.PublicTracks(allowExplicit).AnyAsync(t => t.Id == trackId)) return NotFound();

        var alreadyAdded = await _context.PlaylistTracks
            .AnyAsync(pt => pt.PlaylistId == playlistId && pt.TrackId == trackId);

        if (!alreadyAdded)
        {
            var maxPosition = await _context.PlaylistTracks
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
        var playlist = await _context.Playlists.FindAsync(playlistId);
        if (playlist == null) return NotFound();
        if (!IsOwner(playlist)) return NotFound();

        var link = await _context.PlaylistTracks
            .FirstOrDefaultAsync(pt => pt.PlaylistId == playlistId && pt.TrackId == trackId);

        if (link != null)
        {
            _context.PlaylistTracks.Remove(link);
            await _context.SaveChangesAsync();
        }

        return RedirectToAction(nameof(Details), new { id = playlistId });
    }

    private bool IsOwner(Playlist playlist) => playlist.OwnerId == _userManager.GetUserId(User);
}
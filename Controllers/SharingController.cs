using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize, MusicNavigation, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SharingController(ApplicationDbContext db) : Controller
{
    private string Listener => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private IQueryable<Playlist> Mine => db.Playlists.Where(p => p.OwnerId == Listener);

    [HttpGet]
    public async Task<IActionResult> Manage(int id, CancellationToken ct)
    {
        var playlist = await Mine.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (playlist == null) return NotFound();
        ViewBag.Playlist = playlist;
        return View(await db.PlaylistGuests.AsNoTracking().Include(g => g.User)
            .Where(g => g.PlaylistId == id && (g.UserId != null || g.ExpiresAt > DateTime.UtcNow))
            .OrderBy(g => g.Id).Take(60).ToListAsync(ct));
    }

    [HttpPost]
    public async Task<IActionResult> Invite(int id, bool canEdit, CancellationToken ct)
    {
        if (!await Mine.AnyAsync(p => p.Id == id, ct)) return NotFound();
        var guests = db.PlaylistGuests.Where(g => g.PlaylistId == id);
        await guests.Where(g => g.UserId == null && g.ExpiresAt <= DateTime.UtcNow).ExecuteDeleteAsync(ct);
        if (await guests.CountAsync(ct) >= 60) return Conflict("Revoke an invitation before adding another.");
        var code = PlaylistSharing.Code();
        db.PlaylistGuests.Add(new PlaylistGuest { PlaylistId = id, CanEdit = canEdit,
            InviteHash = PlaylistSharing.Hash(code), ExpiresAt = DateTime.UtcNow.AddDays(1) });
        await db.SaveChangesAsync(ct);
        TempData[$"Invite-{id}"] = code;
        return RedirectToAction(nameof(Manage), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Accept(string? code, CancellationToken ct)
    {
        if (code?.Trim().Length != 32) return InvalidCode();
        var hash = PlaylistSharing.Hash(code);
        var invite = await db.PlaylistGuests.SingleOrDefaultAsync(g => g.InviteHash == hash &&
            g.UserId == null && g.ExpiresAt > DateTime.UtcNow && g.Playlist.OwnerId != Listener, ct);
        if (invite == null || await PlaylistSharing.Invited(db, invite.PlaylistId, Listener)) return InvalidCode();
        invite.UserId = Listener;
        invite.InviteHash = null;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return InvalidCode(); }
        return RedirectToAction("Details", "Playlists", new { id = invite.PlaylistId });
    }

    private IActionResult InvalidCode()
    {
        TempData["ShareError"] = "Check the invitation. It may have expired or already been used.";
        return RedirectToAction("Index", "Together", null, "shared-playlists");
    }

    [HttpPost]
    public async Task<IActionResult> Revoke(int id, CancellationToken ct)
    {
        var guest = await db.PlaylistGuests.Include(g => g.Playlist)
            .SingleOrDefaultAsync(g => g.Id == id && (g.Playlist.OwnerId == Listener || g.UserId == Listener), ct);
        if (guest == null) return NotFound();
        var owner = guest.Playlist.OwnerId == Listener;
        await db.PlaylistGuests.Where(g => g.Id == id && (g.Playlist.OwnerId == Listener || g.UserId == Listener))
            .ExecuteDeleteAsync(ct);
        if (owner)
        {
            TempData["AccessNotice"] = "Playlist access revoked.";
            return RedirectToAction(nameof(Manage), new { id = guest.PlaylistId });
        }
        return RedirectToAction("Index", "Together", null, "shared-playlists");
    }
}

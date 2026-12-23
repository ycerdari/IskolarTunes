using System.Data;
using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record PlaylistChange(int PlaylistId, int[]? TrackIds, string? Name = null, int[]? Original = null);
public sealed record PlaylistResult(int Id, int Added, bool Conflict = false);

public sealed class PlaylistEditor(ApplicationDbContext db, UserSettingsService settings)
{
    public const int MaxBatch = 10000;

    public async Task<PlaylistResult?> SaveAsync(string user, PlaylistChange change, CancellationToken ct)
    {
        var ids = change.TrackIds;
        if (ids == null || ids.Length is 0 or > MaxBatch || ids.Any(id => id <= 0)
            || change.PlaylistId < 0 || change.Original?.Length > MaxBatch) return null;
        var creating = change.PlaylistId == 0;
        var name = change.Name?.Trim();
        if (creating && (string.IsNullOrEmpty(name) || name.Length > Playlist.MaxNameLength || change.Original != null)) return null;

        // Share the same row lock as AddTrack. Never replace a collaborator's newer order.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        Playlist playlist;
        if (creating)
        {
            playlist = new Playlist { OwnerId = user, Name = name!, IsPublic = false };
        }
        else
        {
            var owned = db.EditableBy(user).Where(p => p.Id == change.PlaylistId);
            if (await owned.ExecuteUpdateAsync(u => u.SetProperty(p => p.Name, p => p.Name), ct) != 1) return null;
            playlist = await owned.SingleAsync(ct);
        }

        var allowed = db.Tracks.PublicTracks(await settings.AllowsExplicitAsync(user, ct));
        // Use small batches to keep SQL Server parameter counts bounded.
        var distinct = ids.Distinct().ToArray();
        foreach (var batch in distinct.Chunk(500))
            if (await allowed.CountAsync(t => batch.Contains(t.Id), ct) != batch.Length) return null;

        // Reserve hidden slots as well, after authorizing and locking the playlist.
        var links = creating ? new List<PlaylistTrack>() : await db.PlaylistTracks.IgnoreQueryFilters()
            .Where(p => p.PlaylistId == playlist.Id).OrderBy(p => p.Position).ThenBy(p => p.TrackId).ToListAsync(ct);
        int added = 0;
        if (change.Original != null)
        {
            var visible = await db.PlaylistTracks.Where(p => p.PlaylistId == playlist.Id
                && allowed.Any(t => t.Id == p.TrackId))
                .OrderBy(p => p.Position).ThenBy(p => p.TrackId).ToListAsync(ct);
            if (!Reorder(visible, change.Original, ids)) return new(playlist.Id, 0, true);
        }
        else
        {
            if (creating) db.Playlists.Add(playlist);
            var existing = links.Select(p => p.TrackId).ToHashSet();
            var pos = links.LastOrDefault()?.Position ?? 0;
            foreach (var id in distinct.Where(id => !existing.Contains(id)))
            {
                db.PlaylistTracks.Add(new PlaylistTrack { Playlist = playlist, TrackId = id, Position = ++pos });
                added++;
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(playlist.Id, added);
    }

    public static bool Reorder(IReadOnlyList<PlaylistTrack> visible, int[] original, int[] order)
    {
        if (!visible.Select(row => row.TrackId).SequenceEqual(original)
            || order.Length != original.Length || !order.ToHashSet().SetEquals(original)) return false;
        var slots = visible.Select(row => row.Position).ToArray();
        var byId = visible.ToDictionary(row => row.TrackId);
        for (int i = 0; i < order.Length; i++) byId[order[i]].Position = slots[i];
        return true;
    }
}

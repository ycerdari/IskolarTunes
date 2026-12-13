using System.Text.Json;
using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record PlaybackState(int[] Ids, int TrackId, double Seconds, bool Playing, double Speed = 1);
public sealed record PlaybackChange(PlaybackState? State, Guid Revision, string? Code = null);
public sealed record RoomState(string Host, PlaybackState State, DateTime Started, DateTime Updated);

public sealed class SharedPlayback(ApplicationDbContext db)
{
    public static bool Valid(PlaybackState? state) => state is { Ids.Length: > 0 and <= 60 }
        && state.Ids.All(id => id > 0) && state.Ids.Distinct().Count() == state.Ids.Length
        && state.Ids.Contains(state.TrackId) && double.IsFinite(state.Seconds)
        && state.Seconds >= 0 && state.Speed is >= .5 and <= 2;

    public async Task<PlaybackState?> Filter(string user, PlaybackState? state, CancellationToken ct)
    {
        if (!Valid(state)) return null;
        if (!await db.Users.AnyAsync(u => u.Id == user && u.AdminSuspendedAt == null && u.AdminArchivedAt == null, ct))
            return null;
        var disabled = await db.UserSettings.Where(s => s.UserId == user &&
            ((s.Key == "priv" && s.Value == "1") || (s.Key == "expl" && s.Value == "0")))
            .Select(s => s.Key).ToListAsync(ct);
        if (disabled.Contains("priv")) return null;
        var ids = state!.Ids;
        var allowed = await db.Tracks.AsNoTracking().PublicTracks(!disabled.Contains("expl"))
            .Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.DurationSeconds, ct);
        if (!allowed.TryGetValue(state.TrackId, out var duration) || duration <= 0) return null;
        return state with { Ids = ids.Where(allowed.ContainsKey).ToArray(), Seconds = Math.Min(state.Seconds, duration) };
    }

    public static PlaybackState FromBookmark(PlaybackBookmark row) =>
        new(JsonSerializer.Deserialize<int[]>(row.Queue) ?? [], row.TrackId, row.Seconds, false);

    public async Task<Guid?> Save(string user, Guid revision, PlaybackState? state, CancellationToken ct)
    {
        var row = await db.PlaybackBookmarks.SingleOrDefaultAsync(b => b.UserId == user, ct);
        if ((row?.Revision ?? Guid.Empty) != revision) return null;
        if (state == null)
        {
            if (row == null) return Guid.Empty;
            db.PlaybackBookmarks.Remove(row);
        }
        else
        {
            if (row == null)
            {
                row = new PlaybackBookmark { UserId = user };
                db.PlaybackBookmarks.Add(row);
            }
            row.TrackId = state.TrackId;
            row.Queue = JsonSerializer.Serialize(state.Ids);
            row.Seconds = state.Seconds;
            row.UpdatedAt = DateTime.UtcNow;
            row.Revision = Guid.NewGuid();
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return null; }
        return state == null ? Guid.Empty : row!.Revision;
    }
}

// Ephemeral, single-server rooms. Only the host publishes. Guests need a random
// capability plus an active account. Never persist room codes or listening history here.
public sealed class ListeningRooms(TimeProvider time)
{
    private readonly Dictionary<string, RoomState> rooms = new();
    private readonly object gate = new();

    private DateTime Sweep()
    {
        var now = time.GetUtcNow().UtcDateTime;
        foreach (var expired in rooms.Where(pair => now - pair.Value.Updated > TimeSpan.FromSeconds(45)
            || now - pair.Value.Started > TimeSpan.FromHours(2)).Select(pair => pair.Key).ToList())
            rooms.Remove(expired);
        return now;
    }

    public string? Publish(string user, string? code, PlaybackState state)
    {
        lock (gate)
        {
            var now = Sweep();
            if (string.IsNullOrEmpty(code))
            {
                foreach (var old in rooms.Where(x => x.Value.Host == user).Select(x => x.Key).ToList()) rooms.Remove(old);
                if (rooms.Count >= 500) return null;
                code = PlaylistSharing.Code();
                rooms.Add(code, new RoomState(user, state, now, now));
            }
            else
            {
                if (!rooms.TryGetValue(code, out var room) || room.Host != user) return null;
                rooms[code] = room with { State = state, Updated = now };
            }
            return code;
        }
    }

    public RoomState? Read(string code)
    {
        lock (gate) { Sweep(); return rooms.GetValueOrDefault(code); }
    }

    public void End(string user, string code)
    {
        lock (gate)
        {
            if (rooms.TryGetValue(code, out var room) && room.Host == user) rooms.Remove(code);
        }
    }
}

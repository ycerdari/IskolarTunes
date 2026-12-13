using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record MixPick(int Id, string Title, string Artist, string ArtistId, string? Genre,
    string College, int Seconds, bool Cover, bool Liked, bool Following, int Plays)
{
    public int Score => (Following ? 5 : 0) + (Liked ? 4 : 0) + Math.Min(Plays, 3);
    public string Reason => Following ? "From an artist you follow" : Liked ? "In your liked songs"
        : Plays > 0 ? "From your listening history" : "Campus discovery";
}

public sealed class SmartMixService(ApplicationDbContext db, UserSettingsService settings)
{
    public async Task<IReadOnlyList<MixPick>> Preview(string user, SmartMix rule, bool neutral, CancellationToken ct)
    {
        var tracks = db.Tracks.AsNoTracking().PublicTracks(await settings.AllowsExplicitAsync(user, ct));
        if (!string.IsNullOrWhiteSpace(rule.Genre))
            tracks = SemesterSoundtrack.MatchGenres(tracks, [rule.Genre.Trim()]);
        if (!string.IsNullOrWhiteSpace(rule.Artist))
            tracks = tracks.Where(t => t.Uploader!.ArtistProfile!.StageName.Contains(rule.Artist.Trim()));
        if (!string.IsNullOrWhiteSpace(rule.College)) tracks = tracks.Where(t => t.College == rule.College);
        // Upload dates are selected in Manila, including the entire final day.
        if (rule.From is DateOnly from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(-8);
            tracks = tracks.Where(t => t.UploadedAt >= start);
        }
        if (rule.Until is DateOnly until)
        {
            var end = until.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(16);
            tracks = tracks.Where(t => t.UploadedAt < end);
        }
        if (!neutral && rule.Unplayed) tracks = tracks.Where(t => !t.Plays.Any(p => p.UserId == user));
        var query = tracks.Select(t => new
        {
            t.Id, t.Title, t.UploaderId, t.Uploader!.ArtistProfile!.StageName, t.Genre, t.College,
            t.DurationSeconds, Cover = t.CoverImagePath != null, t.UploadedAt, t.PlayCount,
            Liked = !neutral && t.Likes.Any(l => l.UserId == user),
            Following = !neutral && db.Follows.Any(f => f.UserId == user && f.ArtistProfileId == t.Uploader.ArtistProfile.Id),
            Plays = neutral ? 0 : t.Plays.Count(p => p.UserId == user)
        });
        var pool = await query.OrderByDescending(t => t.Following).ThenByDescending(t => t.Liked)
            .ThenByDescending(t => t.Plays > 0).ThenBy(t => t.PlayCount).ThenByDescending(t => t.UploadedAt)
            .ThenBy(t => t.Id).Take(SemesterSoundtrack.CandidateLimit)
            .Select(t => new MixPick(t.Id, t.Title, t.StageName, t.UploaderId, t.Genre, t.College,
                t.DurationSeconds, t.Cover, t.Liked, t.Following, t.Plays)).ToListAsync(ct);
        return Rotate(pool, DateOnly.FromDateTime(DateTime.UtcNow).DayNumber);
    }

    public static IReadOnlyList<MixPick> Rotate(IEnumerable<MixPick> pool, int day)
    {
        var artists = pool.DistinctBy(p => p.Id).OrderByDescending(p => p.Score)
            .GroupBy(p => p.ArtistId).Select(g => new Queue<MixPick>(g)).ToList();
        if (artists.Count == 0) return [];
        var offset = day % artists.Count;
        var rotation = artists.Skip(offset).Concat(artists.Take(offset)).ToArray();
        var picks = new List<MixPick>();
        while (picks.Count < 30)
        {
            var round = rotation.Where(a => a.Count > 0).OrderByDescending(a => a.Peek().Score).ToArray();
            if (round.Length == 0) break;
            foreach (var artist in round.Take(30 - picks.Count)) picks.Add(artist.Dequeue());
        }
        return picks;
    }
}

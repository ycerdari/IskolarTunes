using System.Globalization;
using IskolarTunes.Data;
using IskolarTunes.Models;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record RewindPeriod(DateOnly? Start, DateOnly? End, DateTime? FromUtc, DateTime UntilUtc)
{
    public string Label => Start is { } start && End is { } end
        ? $"{start.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)} – {end.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}"
        : "All recorded history";
}

public sealed record RewindTrack(int Id, string Title, string ArtistId, string ArtistName,
    string College, string? Genre, int DurationSeconds, bool HasCover, int Plays, DateTime FirstPlayUtc);
public sealed record RewindArtist(string Id, string Name, long Plays, int Tracks);
public sealed record RewindCollege(string Name, long Plays, int Tracks);
public sealed record RewindChapter(int Year, int Half, long Plays);
public sealed record RewindSummary(long Plays, int Tracks, int Artists, int Colleges,
    DateTime? FirstPlayUtc, IReadOnlyList<RewindArtist> TopArtists,
    IReadOnlyList<RewindCollege> CollegeBreakdown, IReadOnlyList<RewindTrack> Soundtrack);

public static class IskoRewind
{
    private static readonly TimeSpan ManilaOffset = TimeSpan.FromHours(8);

    // A custom academic period uses inclusive Manila calendar dates. No assumed PUP calendar.
    public static bool TryPeriod(string? from, string? to, DateTime nowUtc, out RewindPeriod period)
    {
        nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        period = new(null, null, null, nowUtc);
        if (string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to)) return true;
        var today = DateOnly.FromDateTime(nowUtc.Add(ManilaOffset));
        if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
            || !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
            || start < new DateOnly(1900, 1, 1) || start > end || end > today)
            return false;
        var begin = DateTime.SpecifyKind(start.ToDateTime(TimeOnly.MinValue).Subtract(ManilaOffset), DateTimeKind.Utc);
        var exclusiveEnd = DateTime.SpecifyKind(end.AddDays(1).ToDateTime(TimeOnly.MinValue).Subtract(ManilaOffset), DateTimeKind.Utc);
        period = new(start, end, begin, exclusiveEnd < nowUtc ? exclusiveEnd : nowUtc);
        return true;
    }

    public static IQueryable<TrackPlay> EligiblePlays(ApplicationDbContext db, string userId, RewindPeriod period, bool allowExplicit)
    {
        var tracks = db.Tracks.AsNoTracking().PublicTracks(allowExplicit).Where(t => t.UploaderId != userId);
        var plays = db.TrackPlays.AsNoTracking().Where(p => p.UserId == userId && p.PlayedAt < period.UntilUtc
            && tracks.Any(t => t.Id == p.TrackId));
        if (period.FromUtc is { } from) plays = plays.Where(p => p.PlayedAt >= from);
        return plays;
    }

    // Aggregate on the database side; never retrieve every raw listening event into the controller.
    public static IQueryable<RewindTrack> TrackSummaries(ApplicationDbContext db, string userId, RewindPeriod period, bool allowExplicit)
    {
        var counts = EligiblePlays(db, userId, period, allowExplicit).GroupBy(p => p.TrackId)
            .Select(g => new { Id = g.Key, Plays = g.Count(), First = g.Min(p => p.PlayedAt) });
        return from t in db.Tracks.AsNoTracking().PublicTracks(allowExplicit)
               join count in counts on t.Id equals count.Id
               select new RewindTrack(t.Id, t.Title, t.UploaderId, t.Uploader!.ArtistProfile!.StageName,
                   t.College, t.Genre, t.DurationSeconds, t.CoverImagePath != null && t.CoverImagePath != "", count.Plays, count.First);
    }

    public static RewindSummary Summarize(IEnumerable<RewindTrack> tracks)
    {
        var rows = tracks.ToArray();
        var artists = rows.GroupBy(t => t.ArtistId, StringComparer.Ordinal)
            .Select(g => new RewindArtist(g.Key, g.First().ArtistName, g.Sum(t => (long)t.Plays), g.Count()))
            .OrderByDescending(a => a.Plays).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.Id, StringComparer.Ordinal).ToArray();
        var colleges = rows.Where(t => Colleges.Filters.Contains(t.College, StringComparer.Ordinal))
            .GroupBy(t => t.College, StringComparer.Ordinal)
            .Select(g => new RewindCollege(g.Key, g.Sum(t => (long)t.Plays), g.Count()))
            .OrderByDescending(c => c.Plays).ThenBy(c => c.Name, StringComparer.Ordinal).ToArray();
        var soundtrack = rows.OrderByDescending(t => t.Plays).ThenBy(t => t.FirstPlayUtc).ThenBy(t => t.Id)
            .Take(12).ToArray();
        return new(rows.Sum(t => (long)t.Plays), rows.Length, artists.Length, colleges.Length,
            rows.Length == 0 ? null : rows.Min(t => t.FirstPlayUtc), artists.Take(5).ToArray(), colleges, soundtrack);
    }
}

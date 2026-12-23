using IskolarTunes.ViewModels;
using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record PassportDiscovery(string College, int TrackId, string ArtistId);
public sealed record PassportStamp(string College, int TrackCount, int ArtistCount)
{
    public bool Earned => TrackCount > 0;
}

public static class MusicPassport
{
    // Only the currently supported named campus colleges; Other is not a campus stamp.
    public static IReadOnlyList<PassportStamp> BuildStamps(IEnumerable<PassportDiscovery> discoveries)
    {
        var items = discoveries.ToLookup(x => x.College, StringComparer.Ordinal);
        return Colleges.Filters.Select(college => new PassportStamp(college,
            items[college].Select(x => x.TrackId).Distinct().Count(),
            items[college].Select(x => x.ArtistId).Distinct(StringComparer.Ordinal).Count())).ToArray();
    }

    // No extra tracking, no public leaderboard, no credit for own music or ineligible tracks.
    public static IQueryable<PassportDiscovery> Discoveries(ApplicationDbContext db, string userId, bool allowExplicit) =>
        from track in db.Tracks.AsNoTracking().PublicTracks(allowExplicit)
        where track.UploaderId != userId && Colleges.Filters.Contains(track.College)
            && track.Plays.Any(p => p.UserId == userId)
        select new PassportDiscovery(track.College, track.Id, track.UploaderId);

    // Return at most one row per college in a single database round trip.
    public static IQueryable<PassportSuggestion> Suggestions(ApplicationDbContext db, string userId, bool allowExplicit) =>
        db.Tracks.AsNoTracking().PublicTracks(allowExplicit)
            .Where(t => Colleges.Filters.Contains(t.College) && t.UploaderId != userId)
            .GroupBy(t => t.College)
            .Select(g => g.OrderBy(t => t.Plays.Any(p => p.UserId == userId))
                .ThenBy(t => t.PlayCount).ThenByDescending(t => t.UploadedAt).ThenBy(t => t.Id)
                .Select(t => new PassportSuggestion(t.Id, t.Title, t.Uploader!.ArtistProfile!.StageName,
                    t.College, t.Genre, t.DurationSeconds, t.CoverImagePath != null && t.CoverImagePath != ""))
                .First());
}

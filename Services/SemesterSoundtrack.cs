using IskolarTunes.Data;

namespace IskolarTunes.Services;

public sealed record SemesterActivity(string Code, string Label, string MixName, string[] Genres);
public sealed record SemesterTrack(int Id, string Title, string ArtistId, string ArtistName,
    string College, int DurationSeconds, string? Genre, bool HasCover, int PlayCount, bool LikedByMe = false, int LikeCount = 0);
public sealed record SemesterMix(IReadOnlyList<SemesterTrack> Tracks, int TotalSeconds, int MatchingCount);

// Pure, deterministic recommendation logic; no external service or listening history required.
public static class SemesterSoundtrack
{
    public static readonly IReadOnlyList<SemesterActivity> Activities = new[]
    {
        new SemesterActivity("coding", "Coding", "Code & Chill", ["Lo-fi", "Electronic", "Instrumental", "Ambient", "Jazz"]),
        new SemesterActivity("study", "Studying for an exam", "Focus Mode", ["Instrumental", "Classical", "Ambient", "Lo-fi", "New Age"]),
        new SemesterActivity("research", "Writing a research paper", "Research Rhythm", ["Instrumental", "Jazz", "Ambient", "Classical", "Lo-fi"]),
        new SemesterActivity("commute", "Commuting", "Biyahe Beats", ["Pop", "Indie", "Rock", "Hip-Hop", "R&B"]),
        new SemesterActivity("break", "Taking a break", "Pahinga Muna", ["Acoustic", "Chillout", "Bossa Nova", "Folk", "Soul"]),
        new SemesterActivity("creative", "Creating artwork", "Creative Flow", ["Alternative", "Indie", "Cinematic", "Electronic", "Jazz"])
    };
    public static readonly int[] Durations = [15, 30, 60, 90];
    public const int MaxTracks = 30;
    public const int CandidateLimit = 600;

    public static SemesterActivity? FindActivity(string? code) => Activities.FirstOrDefault(a => a.Code == code);
    public static bool ValidDuration(int minutes) => Durations.Contains(minutes);

    // This predicate handles both legacy genre metadata and the current multi-genre model.
    public static IQueryable<Track> MatchGenres(IQueryable<Track> tracks, string[] genres) =>
        tracks.Where(t => (t.Genre != null && genres.Contains(t.Genre)) ||
            t.TrackGenres.Any(g => genres.Contains(g.Genre.Name) || (g.CustomName != null && genres.Contains(g.CustomName))));

    public static IQueryable<Track> Eligible(IQueryable<Track> tracks, int targetSeconds) =>
        tracks.PublicTracks().Where(t => !t.IsExplicit && t.DurationSeconds > 0 && t.DurationSeconds <= targetSeconds);

    // Greedy duration fitting, with one artist per round where the catalogue permits.
    // Prefer activity matches; general discovery is allowed only when explicitly requested.
    public static SemesterMix Build(IEnumerable<SemesterTrack> matching, IEnumerable<SemesterTrack> fallback, int minutes, bool allowFallback)
    {
        if (!ValidDuration(minutes)) return new SemesterMix(Array.Empty<SemesterTrack>(), 0, 0);
        int remaining = minutes * 60;
        var selected = new List<SemesterTrack>();
        var usedIds = new HashSet<int>();
        var artistCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        void Fill(IEnumerable<SemesterTrack> candidates)
        {
            var pool = candidates.Where(t => t.Id > 0 && t.DurationSeconds > 0 && t.DurationSeconds <= remaining)
                .DistinctBy(t => t.Id).ToList();
            while (selected.Count < MaxTracks)
            {
                var next = pool.Where(t => t.DurationSeconds <= remaining && !usedIds.Contains(t.Id))
                    .OrderBy(t => artistCounts.GetValueOrDefault(t.ArtistId))
                    .ThenBy(t => t.PlayCount).ThenByDescending(t => t.DurationSeconds).ThenBy(t => t.Id)
                    .FirstOrDefault();
                if (next is null) break;
                selected.Add(next);
                usedIds.Add(next.Id);
                artistCounts[next.ArtistId] = artistCounts.GetValueOrDefault(next.ArtistId) + 1;
                remaining -= next.DurationSeconds;
            }
        }

        Fill(matching);
        int matchingCount = selected.Count;
        if (allowFallback && remaining > 0) Fill(fallback);
        return new SemesterMix(selected, minutes * 60 - remaining, matchingCount);
    }
}

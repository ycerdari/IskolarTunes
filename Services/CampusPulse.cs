namespace IskolarTunes.Services;

public sealed record PulseVibe(string Code, string Label, string Description, string[] Genres);
public sealed record PulseShare(PulseVibe Vibe, int ApproximatePercent);
public sealed record PulseTally(string Code, int Count);

public static class CampusPulse
{
    public const int MinimumParticipants = 10;
    public const int MinimumPerVibe = 5;
    public const int MixLimit = 12;

    public static IReadOnlyList<PulseVibe> Vibes { get; } = Array.AsReadOnly(new PulseVibe[]
    {
        new("chill", "Chill", "Easygoing songs for a little pahinga.", ["Acoustic", "Chillout", "Bossa Nova", "Jazz", "Reggae", "Lo-fi"]),
        new("focus", "Focus", "A steady soundtrack for getting things done.", ["Instrumental", "Ambient", "Classical", "Lo-fi", "New Age"]),
        new("energy", "Energy", "Upbeat rhythms for a lively day.", ["Dance", "Electronic", "Funk", "Hip-Hop", "Pop", "Rock", "House"]),
        new("sentimental", "Sentimental", "Reflective melodies and heartfelt stories.", ["Acoustic", "Folk", "Indie", "R&B", "Soul", "Blues"])
    });

    public static DateOnly Day(DateTime utcNow) => DateOnly.FromDateTime(TimeHelper.ToManila(utcNow));
    public static PulseVibe? Find(string? code) => Vibes.FirstOrDefault(v => v.Code == code);

    // Only sufficiently large categories contribute to the published distribution AND mix.
    // Percentages are coarse shares of publishable selections, not of all participants.
    public static IReadOnlyList<PulseShare> Publish(IEnumerable<PulseTally> tallies)
    {
        var counts = tallies.Where(t => Find(t.Code) != null && t.Count > 0)
            .GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.Sum(t => t.Count));
        if (counts.Values.Sum() < MinimumParticipants) return Array.Empty<PulseShare>();
        var eligible = Vibes.Where(v => counts.GetValueOrDefault(v.Code) >= MinimumPerVibe)
            .ToArray();
        var total = eligible.Sum(v => counts[v.Code]);
        if (total == 0) return Array.Empty<PulseShare>();
        return eligible.Select(v => new PulseShare(v,
            (int)(Math.Round(10d * counts[v.Code] / total, MidpointRounding.AwayFromZero) * 10)))
            .OrderByDescending(s => s.ApproximatePercent).ToArray();
    }

    public static string[] MixGenres(IReadOnlyList<PulseShare> shares)
    {
        if (shares.Count == 0) return Array.Empty<string>();
        var leadingShare = shares.Max(s => s.ApproximatePercent);
        return shares.Where(s => s.ApproximatePercent == leadingShare)
            .SelectMany(s => s.Vibe.Genres).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}

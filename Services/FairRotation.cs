using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record RotationCandidate(int Id, string ArtistId, string College, int Plays, DateTime UploadedAt);

/// <summary>One representative song per artist, with a daily rotating, college-interleaved order.</summary>
public static class FairRotation
{
    public const int Limit = 20;
    public const int HomeLimit = 5;

    public static async Task<IReadOnlyList<int>> PickAsync(IQueryable<Track> publicTracks, DateTime utcDay,
        CancellationToken cancellationToken = default)
    {
        var candidates = await publicTracks.Select(t => new RotationCandidate(t.Id, t.UploaderId,
            t.College, t.PlayCount, t.UploadedAt)).ToListAsync(cancellationToken);
        return Pick(candidates, utcDay);
    }

    public static IReadOnlyList<int> Pick(IEnumerable<RotationCandidate> candidates, DateTime utcDay)
    {
        var representatives = candidates.GroupBy(t => t.ArtistId, StringComparer.Ordinal)
            .Select(g => g.OrderBy(t => t.Plays).ThenByDescending(t => t.UploadedAt).ThenBy(t => t.Id).First());
        var groups = representatives.GroupBy(t => t.College, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new Queue<RotationCandidate>(g.OrderBy(t => t.ArtistId, StringComparer.Ordinal)))
            .ToArray();
        var order = new List<int>();
        while (groups.Any(g => g.Count > 0))
            foreach (var group in groups)
                if (group.TryDequeue(out var candidate)) order.Add(candidate.Id);
        if (order.Count == 0) return order;

        // A sliding daily window covers every artist for a stable catalogue. Offset is based on UTC date.
        var day = DateOnly.FromDateTime(utcDay).DayNumber;
        var step = order.Count <= HomeLimit ? 1 : HomeLimit;
        var offset = (int)(((long)day * step) % order.Count);
        return Enumerable.Range(0, Math.Min(Limit, order.Count))
            .Select(i => order[(offset + i) % order.Count]).ToArray();
    }
}

using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

// The six public instrumentals and portraits are illustrative designs, not user accounts.
// Production shows the sampler only on an empty discovery page. Development can also
// show it over the original untouched five-song seed. The actual catalogue is unchanged.
internal static class GuestSampler
{
    private static readonly GuestSong[] Samples =
    [
        Sample(0, "Quiet Current", "Aya Cruz", "CAL"),
        Sample(1, "Blue Hour", "Nico Reyes", "CCIS"),
        Sample(2, "Open Window", "Silong", "CE"),
        Sample(3, "Paper Satellites", "Isa Luna", "CAL"),
        Sample(4, "Morning Signal", "Kanto", "CCIS"),
        Sample(5, "Sa Lilim", "Tala", "COC")
    ];

    private static GuestSong Sample(int index, string title, string artist, string college) =>
        new(-1 - index, title, $"sample-{index}", artist, null, false, true, college, index);

    public static async Task<bool> UseAsync(IQueryable<Track> songs, bool development, CancellationToken ct)
    {
        if (!development) return !await songs.AnyAsync(ct);
        var rows = await songs.OrderBy(t => t.Id).Select(t => new { t.AudioFilePath, t.Title }).Take(6).ToListAsync(ct);
        return rows.Count == 0 || rows.Count == 5 &&
            rows.Select(r => r.AudioFilePath).Distinct().Count() == 5 &&
            rows.All(r => DatabaseSeeder.DemoFrequency(r.AudioFilePath) != null &&
                Samples.Any(s => s.Title == r.Title));
    }

    public static GuestPage Page(string? college)
    {
        string[] units = ["CCIS", "CAL", "CE", "COC"];
        if (!units.Contains(college)) college = null;
        var songs = Samples.Where(s => college == null || college == s.College).ToList();
        return new GuestPage("Discover", songs, 1, false, null, null, [])
        {
            IsSampler = true, Colleges = units, College = college,
            Artists = songs.Select(s => new GuestArtist(s.ArtistId, s.Artist, false, s.Sample)).ToList()
        };
    }
}

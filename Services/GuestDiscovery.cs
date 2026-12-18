using IskolarTunes.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record GuestSong(int Id, string Title, string ArtistId, string Artist, string? Genre,
    bool Cover, bool Preview, string? College = null, int? Sample = null);
public sealed record GuestArtist(string Id, string Name, bool Photo, int? Sample = null);
public sealed record GuestPage(string Heading, List<GuestSong> Songs, int Page, bool More,
    string? Query, string? Genre, List<string> Genres)
{
    public List<GuestArtist> Artists { get; init; } = [];
    public string[] Colleges { get; init; } = [];
    public string? College { get; init; }
    public bool IsSampler { get; init; }
    public bool ArtistsOnly { get; init; }
}

public static class GuestDiscovery
{
    public static IQueryable<Track> Eligible(ApplicationDbContext db) =>
        db.Tracks.AsNoTracking().PublicTracks(allowExplicit: false).Where(t => t.RightsConfirmed);

    public static async Task<IActionResult> Show(Controller controller, ApplicationDbContext db,
        string heading, int page = 1, string? query = null, string? genre = null,
        int? track = null, string? artist = null, bool browse = false, bool home = false,
        string? college = null, bool artistsOnly = false)
    {
        if (page is < 1 or > 1000000 || query?.Length > 200 || genre?.Length > 100)
            return controller.BadRequest();

        var ct = controller.HttpContext.RequestAborted;
        var songs = Eligible(db);
        var env = controller.HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>();
        if (!Colleges.Choices.Contains(college)) college = null;

        // Keep the illustrated sampler completely separate from public uploads.
        // No database rows, profile aliases or permissions are created for samples.
        if (home && await GuestSampler.UseAsync(songs, env.IsDevelopment(), ct))
            return controller.View("Guest", GuestSampler.Page(college));

        var units = home || browse
            ? await songs.Select(t => t.College).Distinct().ToListAsync(ct) : [];
        var genres = browse ? await songs.Where(t => t.Genre != null && t.Genre != "")
            .Select(t => t.Genre!).Distinct().OrderBy(g => g).Take(24).ToListAsync(ct) : [];
        if (college != null) songs = songs.Where(t => t.College == college);
        if (!string.IsNullOrWhiteSpace(genre)) songs = songs.InGenre(genre);
        if (artist != null) songs = songs.Where(t => t.UploaderId == artist);
        if (track != null) songs = songs.Where(t => t.Id == track);
        if (!string.IsNullOrWhiteSpace(query))
            songs = songs.Where(t => t.Title.Contains(query) || t.Uploader!.ArtistProfile!.StageName.Contains(query)
                || (t.Genre != null && t.Genre.Contains(query)) || t.TrackGenres.Any(g => g.Genre.Name.Contains(query))
                || (t.Release != null && t.Release.Title.Contains(query)));

        int size = home ? 6 : 12;
        var artists = new List<GuestArtist>();
        if (home || artistsOnly)
        {
            // Page distinct profiles independently, so one artist with six songs
            // cannot crowd all the other eligible artists off the shelf.
            artists = await db.ArtistProfiles.AsNoTracking()
                .Where(p => songs.Any(t => t.UploaderId == p.UserId))
                .OrderByDescending(p => p.CreatedAt).ThenBy(p => p.UserId)
                .Skip((page - 1) * size).Take(size + 1)
                .Select(p => new GuestArtist(p.UserId, p.StageName,
                    p.ProfilePhotoPath != null && p.ProfilePhotoPath != "", null))
                .ToListAsync(ct);
        }

        var cards = new List<GuestSong>();
        bool more = artists.Count > size;
        if (!artistsOnly)
        {
            var since = DateTime.UtcNow.AddDays(-7);
            var ordered = home
                ? songs.OrderByDescending(t => t.Plays.Count(p => p.PlayedAt >= since))
                    .ThenByDescending(t => t.FirstPublishedAt ?? t.UploadedAt)
                : songs.OrderByDescending(t => t.UploadedAt);
            var rows = await ordered.ThenByDescending(t => t.Id)
                .Skip((page - 1) * size).Take(size + 1)
                .Select(t => new { t.Id, t.Title, t.UploaderId, t.Uploader!.ArtistProfile!.StageName,
                    t.Genre, t.College, Cover = t.CoverImagePath != null && t.CoverImagePath != "",
                    t.AudioFilePath, t.DurationSeconds })
                .ToListAsync(ct);
            if (track != null || artist != null)
            {
                if (rows.Count == 0) return controller.NotFound();
                heading = track != null ? rows[0].Title : rows[0].StageName;
            }
            more = rows.Count > size;
            cards = rows.Take(size).Select(t => new GuestSong(t.Id, t.Title, t.UploaderId, t.StageName,
                t.Genre, t.Cover, GuestClips.Available(env, t.AudioFilePath, t.DurationSeconds), t.College)).ToList();
        }
        return controller.View("Guest", new GuestPage(heading, cards, page, more, query, genre, genres)
        {
            Artists = artists.Take(size).ToList(), ArtistsOnly = artistsOnly, College = college,
            Colleges = Colleges.Choices.Where(c => units.Contains(c)).ToArray()
        });
    }
}

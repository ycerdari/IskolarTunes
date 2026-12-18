using IskolarTunes.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record GuestSong(int Id, string Title, string ArtistId, string Artist, string? Genre,
    bool Cover, bool Preview);
public sealed record GuestPage(string Heading, List<GuestSong> Songs, int Page, bool More,
    string? Query, string? Genre, List<string> Genres);

public static class GuestDiscovery
{
    public static IQueryable<Track> Eligible(ApplicationDbContext db) =>
        db.Tracks.AsNoTracking().PublicTracks(allowExplicit: false).Where(t => t.RightsConfirmed);

    public static async Task<IActionResult> Show(Controller controller, ApplicationDbContext db,
        string heading, int page = 1, string? query = null, string? genre = null,
        int? track = null, string? artist = null, bool browse = false, bool home = false)
    {
        if (page is < 1 or > 1000000 || query?.Length > 200 || genre?.Length > 100)
            return controller.BadRequest();

        var ct = controller.HttpContext.RequestAborted;
        var songs = Eligible(db);
        var genres = browse ? await songs.Where(t => t.Genre != null && t.Genre != "")
            .Select(t => t.Genre!).Distinct().OrderBy(g => g).Take(24).ToListAsync(ct) : [];
        if (!string.IsNullOrWhiteSpace(genre)) songs = songs.InGenre(genre);
        if (artist != null) songs = songs.Where(t => t.UploaderId == artist);
        if (track != null) songs = songs.Where(t => t.Id == track);
        if (!string.IsNullOrWhiteSpace(query))
            songs = songs.Where(t => t.Title.Contains(query) || t.Uploader!.ArtistProfile!.StageName.Contains(query)
                || (t.Genre != null && t.Genre.Contains(query)) || t.TrackGenres.Any(g => g.Genre.Name.Contains(query))
                || (t.Release != null && t.Release.Title.Contains(query)));

        int size = home ? 6 : 12;
        var rows = await songs.OrderByDescending(t => t.UploadedAt).ThenByDescending(t => t.Id)
            .Skip((page - 1) * size).Take(size + 1)
            .Select(t => new { t.Id, t.Title, t.UploaderId, t.Uploader!.ArtistProfile!.StageName, t.Genre,
                Cover = t.CoverImagePath != null && t.CoverImagePath != "", t.AudioFilePath, t.DurationSeconds })
            .ToListAsync(ct);
        if (track != null || artist != null)
        {
            if (rows.Count == 0) return controller.NotFound();
            heading = track != null ? rows[0].Title : rows[0].StageName;
        }
        var env = controller.HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>();
        var cards = rows.Take(size).Select(t => new GuestSong(t.Id, t.Title, t.UploaderId, t.StageName,
            t.Genre, t.Cover, GuestClips.Available(env, t.AudioFilePath, t.DurationSeconds))).ToList();
        return controller.View("Guest", new GuestPage(heading, cards, page, rows.Count > size, query, genre, genres));
    }
}

using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record SongChoice(int Id, string Title, string ArtistName, bool HasCover);
public sealed record SongPicker(string Scope, IReadOnlyList<SongChoice> Songs,
    int? Selected = null, int? PlaylistId = null, string Search = "");

public static class TrackPicker
{
    public const int PageSize = 30;

    // Always start from the same public catalogue. Callers verify playlist edit access first.
    public static IQueryable<Track> Eligible(ApplicationDbContext db, bool allowExplicit,
        string scope, string? userId = null, int? playlistId = null)
    {
        var songs = db.Tracks.AsNoTracking().PublicTracks(allowExplicit);
        return scope switch
        {
            "dedication" or "capsule" => songs.Where(t => !db.UserSettings.Any(s =>
                s.UserId == t.UploaderId && s.Key == "allowded" && s.Value == "0")),
            "playlist" when playlistId > 0 => songs.Where(t => !db.PlaylistTracks.Any(pt =>
                pt.PlaylistId == playlistId && pt.TrackId == t.Id)),
            "report" => songs,
            "audition" when userId != null => songs.Where(t => t.UploaderId == userId && !t.IsExplicit),
            _ => throw new ArgumentException("Unknown song selection context.", nameof(scope))
        };
    }

    // Read one extra result instead of counting every matching row.
    public static Task<List<SongChoice>> PageAsync(IQueryable<Track> songs, string? search = null,
        int page = 1, int? selectedId = null, CancellationToken ct = default)
    {
        var term = search?.Trim() ?? "";
        if (term.Length > 100) term = term[..100];
        if (term.Length != 0)
            songs = songs.Where(t => t.Title.Contains(term) || t.Uploader!.ArtistProfile!.StageName.Contains(term)
                || t.Id == selectedId);
        return songs.OrderByDescending(t => t.Id == selectedId).ThenBy(t => t.Title).ThenBy(t => t.Id)
            .Skip((Math.Clamp(page, 1, 1000000) - 1) * PageSize).Take(PageSize + 1)
            .Select(t => new SongChoice(t.Id, t.Title, t.Uploader!.ArtistProfile!.StageName,
                t.CoverImagePath != null && t.CoverImagePath != "")).ToListAsync(ct);
    }
}

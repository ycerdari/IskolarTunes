using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class CatalogueService(ApplicationDbContext db, UserSettingsService settings)
{
    private const int ArtistsPerPage = 24;

    public async Task<CatalogueViewModel> GetAsync(string userId, int artistPage = 1)
    {
        var allowExplicit = await settings.AllowsExplicitAsync(userId);
        var tracks = db.Tracks.AsNoTracking().PublicTracks(allowExplicit);
        var genreCounts = await CountGenresAsync(tracks);

        var collegeCounts = await tracks.Where(track => Colleges.Filters.Contains(track.College))
            .GroupBy(track => track.College)
            .Select(group => new { College = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.College, row => row.Count, StringComparer.OrdinalIgnoreCase);
        var typeCounts = await tracks.Where(track => track.Release != null)
            .GroupBy(track => track.Release!.ReleaseType)
            .Select(group => new { Type = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Type, row => row.Count);

        var profiles = db.ArtistProfiles.AsNoTracking().Where(profile => profile.Status == ArtistStatus.Approved);
        var artistCount = await profiles.CountAsync();
        var pageCount = Math.Max(1, (int)Math.Ceiling(artistCount / (double)ArtistsPerPage));
        artistPage = Math.Clamp(artistPage, 1, pageCount);
        var artists = await profiles.OrderBy(profile => profile.StageName).ThenBy(profile => profile.Id)
            .Skip((artistPage - 1) * ArtistsPerPage).Take(ArtistsPerPage)
            .Select(profile => new CatalogueArtist(
                profile.UserId,
                profile.StageName,
                profile.User.PublicFields.HasFlag(ProfileField.College)
                    && (profile.UserId == userId || !db.UserSettings.Any(setting =>
                        setting.UserId == profile.UserId && setting.Key == "vis" && setting.Value == "1"))
                    ? profile.User.College : null,
                tracks.Count(track => track.UploaderId == profile.UserId)))
            .ToListAsync();

        var since = DateTime.UtcNow.AddDays(-7);
        var totals = await tracks.GroupBy(t => 1).Select(g => new
        {
            Total = g.Count(),
            New = g.Count(t => (t.FirstPublishedAt ?? t.UploadedAt) >= since),
            Played = g.Count(t => t.PlayCount > 0)
        }).SingleOrDefaultAsync();
        return new CatalogueViewModel
        {
            PublicSongCount = totals?.Total ?? 0,
            NewThisWeek = totals?.New ?? 0,
            PlayedSongs = totals?.Played ?? 0,
            DedicatedSongCount = await tracks.CountAsync(track => track.Dedications.Any(note => !note.IsHidden)
                && !db.UserSettings.Any(setting => setting.UserId == track.UploaderId
                    && setting.Key == "allowded" && setting.Value == "0")),
            LikedSongCount = await tracks.CountAsync(track => track.Likes.Any(like => like.UserId == userId)),
            Genres = GenreCatalog.Names.Order(StringComparer.OrdinalIgnoreCase)
                .Select(name => new CatalogueFacet(name, name, genreCounts.GetValueOrDefault(name))).ToArray(),
            ReleaseTypes = Enum.GetValues<ReleaseType>()
                .Select(type => new CatalogueFacet(CollectionService.ReleaseTypeLabel(type), type.ToString(), typeCounts.GetValueOrDefault(type))).ToArray(),
            Colleges = Colleges.Filters.Select(name => new CatalogueFacet(name, name, collegeCounts.GetValueOrDefault(name))).ToArray(),
            Artists = artists,
            ArtistPage = artistPage,
            ArtistPageCount = pageCount
        };
    }

    private static async Task<Dictionary<string, int>> CountGenresAsync(IQueryable<Track> tracks)
    {
        // Match every genre representation accepted by the collection filter. Union counts a song
        // once per catalogue tile even when its legacy label and one or more links all match.
        var legacy = tracks.Where(track => track.Genre != null)
            .Select(track => new { track.Id, Name = track.Genre! });
        var linked = tracks.SelectMany(track => track.TrackGenres,
            (track, link) => new { track.Id, link.Genre.Name });
        var custom = tracks.SelectMany(track => track.TrackGenres.Where(link => link.CustomName != null),
            (track, link) => new { track.Id, Name = link.CustomName! });
        return await legacy.Union(linked).Union(custom)
            .Where(item => GenreCatalog.Names.Contains(item.Name))
            .GroupBy(item => item.Name)
            .Select(group => new { Name = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Name, row => row.Count, StringComparer.OrdinalIgnoreCase);
    }
}

using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

internal static class DiscoverMusic
{
    private const int ShelfSize = 10;
    private static readonly ReleaseType[] AlbumTypes =
        [ReleaseType.Album, ReleaseType.EP, ReleaseType.Mixtape, ReleaseType.LiveAlbum, ReleaseType.SoundtrackScore];

    // Each query starts from the listener's public catalogue, before grouping or limiting.
    internal static async Task LoadAsync(HomeViewModel home, ApplicationDbContext db,
        IQueryable<Track> visible, UserSettingsService settings, string userId, DateTime since,
        bool privateSession, CancellationToken ct)
    {
        var eligible = visible.Where(t => t.ReleaseId == null || t.Release!.OwnerId == t.UploaderId);
        home.CollegeCatalogue = await Records(home.College == null
            ? eligible : eligible.Where(t => t.College == home.College)).ToListAsync(ct);
        home.NewAlbums = await Records(eligible.Where(t => t.ReleaseId != null &&
            AlbumTypes.Contains(t.Release!.ReleaseType))).ToListAsync(ct);
        home.NewSingles = await Records(eligible.Where(t => t.ReleaseId == null ||
            t.Release!.ReleaseType == ReleaseType.Single)).ToListAsync(ct);

        var mixes = new SmartMixService(db, settings);
        var picks = (await mixes.Preview(userId, new SmartMix(), privateSession, ct)).Take(ShelfSize).ToList();
        // Load complete player metadata once, including the real like state in private sessions.
        var ids = home.CollegeCatalogue.Concat(home.NewSingles).Where(c => c.IsStandalone)
            .Select(c => c.Id).Concat(picks.Select(p => p.Id)).Distinct().ToArray();
        var tracks = await Project(visible.Where(t => ids.Contains(t.Id)), userId, since)
            .ToDictionaryAsync(t => t.Id, ct);
        foreach (var card in home.CollegeCatalogue.Concat(home.NewSingles).Where(c => c.IsStandalone))
            card.Track = tracks.GetValueOrDefault(card.Id);
        home.MusicForYou = picks.Where(p => tracks.ContainsKey(p.Id))
            .Select(p => (tracks[p.Id], p.Reason)).ToList();

        var playable = from link in db.PlaylistTracks.AsNoTracking()
                       join song in visible on link.TrackId equals song.Id
                       select new { link.PlaylistId, link.Position, song.Id, song.CoverImagePath };
        home.PlaylistsForYou = await db.Playlists.AsNoTracking()
            .Where(p => p.IsPublic && playable.Any(t => t.PlaylistId == p.Id))
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(ShelfSize)
            .Select(p => new HomeCollectionCard
            {
                Id = p.Id, Title = p.Name,
                SongCount = playable.Count(t => t.PlaylistId == p.Id),
                CoverTrackId = playable.Where(t => t.PlaylistId == p.Id && t.CoverImagePath != null)
                    .OrderBy(t => t.Position).ThenBy(t => t.Id).Select(t => (int?)t.Id).FirstOrDefault()
            }).ToListAsync(ct);
    }

    internal static IQueryable<HomeTrackViewModel> Project(IQueryable<Track> query, string? userId, DateTime since) =>
        query.Select(t => new HomeTrackViewModel
        {
            Id = t.Id,
            Title = t.Title,
            ArtistId = t.UploaderId,
            ArtistName = t.Uploader!.ArtistProfile!.StageName,
            College = t.College,
            DurationSeconds = t.DurationSeconds,
            Genre = t.Genre,
            HasCover = t.CoverImagePath != null,
            WeeklyPlays = t.Plays.Count(p => p.PlayedAt >= since),
            LikeCount = t.Likes.Count(),
            LikedByMe = t.Likes.Any(l => l.UserId == userId)
        });

    // A release gets one sleeve even when many songs match. An older upload without a
    // release record is a standalone single, keyed separately so it keeps its own player.
    private static IQueryable<HomeCollectionCard> Records(IQueryable<Track> songs) =>
        songs.GroupBy(t => new
            {
                t.ReleaseId,
                Standalone = t.ReleaseId == null ? (int?)t.Id : null,
                Title = t.ReleaseId == null ? t.Title : t.Release!.Title,
                Type = t.ReleaseId == null ? ReleaseType.Single : t.Release!.ReleaseType,
                CustomType = t.ReleaseId == null ? null : t.Release!.CustomTypeName,
                t.UploaderId,
                Artist = t.Uploader!.ArtistProfile!.StageName
            })
            .OrderByDescending(g => g.Min(t => t.FirstPublishedAt ?? t.UploadedAt))
            .ThenByDescending(g => g.Min(t => t.Id)).Take(ShelfSize)
            .Select(g => new HomeCollectionCard
            {
                Id = g.Key.ReleaseId ?? g.Key.Standalone!.Value, IsStandalone = g.Key.Standalone != null,
                Title = g.Key.Title, Type = g.Key.Type, CustomType = g.Key.CustomType,
                ArtistId = g.Key.UploaderId, Artist = g.Key.Artist,
                College = g.Min(t => t.College) == g.Max(t => t.College) ? g.Min(t => t.College) : null,
                CoverTrackId = g.Min(t => t.CoverImagePath == null ? (int?)null : t.Id),
                SongCount = g.Count()
            });
}

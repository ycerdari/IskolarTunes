using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class CollectionService
{
    private const int MaxTracks = 60;
    private const int MaxGenreLength = 100;
    private readonly ApplicationDbContext _db;
    private readonly UserSettingsService _settings;

    public CollectionService(ApplicationDbContext db, UserSettingsService settings)
    {
        _db = db;
        _settings = settings;
    }

    public async Task<CollectionViewModel?> GetAsync(
        string kind,
        int? id,
        string? college,
        string? genre,
        string? type,
        string userId,
        string? ofUser = null, int page = 1)
    {
        if (page is < 1 or > 1000000) return null;
        var skip = (page - 1) * MaxTracks;
        var selectedCollege = string.IsNullOrWhiteSpace(college) ? string.Empty : college.Trim();
        if (!string.IsNullOrEmpty(selectedCollege) && !Colleges.Filters.Contains(selectedCollege, StringComparer.Ordinal))
            selectedCollege = string.Empty;

        var selectedGenre = string.IsNullOrWhiteSpace(genre) ? string.Empty : genre.Trim();
        if (selectedGenre.Length > MaxGenreLength) selectedGenre = selectedGenre[..MaxGenreLength];

        var selectedType = string.IsNullOrWhiteSpace(type) ? string.Empty : type.Trim();
        if (selectedType.Length > 40) selectedType = selectedType[..40];

        var normalizedKind = kind.Trim().ToLowerInvariant();
        var allowExplicit = await _settings.AllowsExplicitAsync(userId);
        IQueryable<Track> PublicTracks() => _db.Tracks.AsNoTracking().PublicTracks(allowExplicit);   // hides the private helper inside this method
        var tracks = new List<CollectionTrackViewModel>();
        string title;
        string creator = string.Empty;
        string label;
        bool canManagePlaylist = false, publicPlaylist = false;
        int? playlistCoverId = null;
        string? description = null;
        bool canSaveRelease = false;
        bool releaseSaved = false;
        string? releaseSummary = null;
        List<ArtistReleaseViewModel> moreByArtist = [];
        int? releaseYear = null, releaseCoverId = null;
        string? releaseArtistId = null;

        switch (normalizedKind)
        {
            case "liked":
                title = "Liked songs";
                label = "PLAYLIST";
                var likesOf = userId;
                if (!string.IsNullOrEmpty(ofUser) && ofUser != userId)
                {
                    // Someone else's likes: only when they turned on favorites and their profile is visible.
                    var shared = await _db.UserSettings.AsNoTracking()
                        .Where(s => s.UserId == ofUser && (s.Key == "favpub" || s.Key == "vis"))
                        .ToDictionaryAsync(s => s.Key, s => s.Value);
                    var active = await _db.Users.AnyAsync(u => u.Id == ofUser
                        && u.AdminSuspendedAt == null && u.AdminArchivedAt == null);
                    if (!active || shared.GetValueOrDefault("favpub") != "1" || shared.GetValueOrDefault("vis") == "1")
                        return null;
                    likesOf = ofUser;
                }
                tracks = await ProjectTracks(PublicTracks()
                    .Where(track => track.Likes.Any(like => like.UserId == likesOf))
                    .OrderByDescending(track => track.Likes
                        .Where(like => like.UserId == likesOf)
                        .Select(like => (DateTime?)like.LikedAt)
                        .Max()).ThenBy(track => track.Id), userId, skip)
                    .ToListAsync();
                break;

            case "playlist":
                if (id is null or <= 0) return null;
                var playlist = await _db.Playlists.AsNoTracking()
                    .Where(item => item.Id == id.Value)
                    .Select(item => new
                    {
                        item.Id,
                        item.Name,
                        item.OwnerId,
                        item.IsPublic,
                        item.Description,
                        OwnerName = item.Owner!.FullName,
                        StageName = item.Owner.ArtistProfile != null && item.Owner.ArtistProfile.Status == ArtistStatus.Approved
                            ? item.Owner.ArtistProfile.StageName
                            : null
                    })
                    .FirstOrDefaultAsync();
                if (playlist is null || (!playlist.IsPublic && playlist.OwnerId != userId
                    && !await PlaylistSharing.Invited(_db, playlist.Id, userId))) return null;

                title = playlist.Name;
                creator = playlist.StageName ?? playlist.OwnerName;
                label = "PLAYLIST";
                canManagePlaylist = playlist.OwnerId == userId;
                publicPlaylist = playlist.IsPublic;
                description = playlist.Description;
                // The jacket is the first eligible cover in the saved order, even on later pages.
                var orderedTracks =
                    from link in _db.PlaylistTracks.AsNoTracking()
                    join song in PublicTracks() on link.TrackId equals song.Id
                    where link.PlaylistId == playlist.Id
                    orderby link.Position, link.TrackId
                    select song;
                playlistCoverId = await orderedTracks.Where(song => song.CoverImagePath != null)
                    .Select(song => (int?)song.Id).FirstOrDefaultAsync();
                tracks = await ProjectTracks(orderedTracks, userId, skip).ToListAsync();
                break;

            case "release":
                if (id is null or <= 0) return null;
                var release = await _db.Releases.AsNoTracking()
                    .Where(r => r.Id == id && r.Owner!.ArtistProfile != null &&
                        r.Owner.ArtistProfile.Status == ArtistStatus.Approved)
                    .Select(r => new { r.Id, r.Title, r.Year, r.ReleaseType, r.CustomTypeName,
                        r.OwnerId, OwnerName = r.Owner!.FullName, StageName = r.Owner.ArtistProfile!.StageName })
                    .SingleOrDefaultAsync();
                if (release == null) return null;

                var visible = _db.Tracks.AsNoTracking().PublicTracks(allowExplicit || release.OwnerId == userId)
                    .Where(t => t.UploaderId == release.OwnerId);
                var songs = visible.Where(t => t.ReleaseId == release.Id);
                var totals = await songs.GroupBy(t => t.ReleaseId)
                    .Select(g => new { Count = g.Count(), Seconds = g.Sum(t => (long)t.DurationSeconds) })
                    .SingleOrDefaultAsync();
                if (totals == null || skip >= totals.Count) return null;

                title = release.Title;
                creator = release.StageName ?? release.OwnerName;
                label = ReleaseTypeLabel(release.ReleaseType, release.CustomTypeName);
                releaseYear = release.Year;
                releaseArtistId = release.OwnerId;
                releaseSummary = $"{totals.Count} {(totals.Count == 1 ? "song" : "songs")}";
                if (totals.Seconds > 0)
                    releaseSummary += $" · {totals.Seconds / 60} min {totals.Seconds % 60} sec";
                releaseCoverId = await songs.Where(t => t.CoverImagePath != null)
                    .OrderBy(t => t.Id).Select(t => (int?)t.Id).FirstOrDefaultAsync();
                tracks = await ProjectTracks(songs.OrderBy(t => t.UploadedAt).ThenBy(t => t.Id), userId, skip)
                    .ToListAsync();
                moreByArtist = await ReleaseCatalog.ForArtist(_db, visible, release.OwnerId)
                    .Where(r => r.Id != release.Id).NewestFirst().Take(6).Sleeves(visible).ToListAsync();
                canSaveRelease = release.ReleaseType is ReleaseType.Album or ReleaseType.Single or ReleaseType.EP or ReleaseType.Mixtape;
                if (canSaveRelease)
                    releaseSaved = await _db.LibrarySavedReleases.AnyAsync(item => item.UserId == userId && item.ReleaseId == release.Id);
                break;

            case "filter":
                var filteredTracks = ApplyGenreFilter(PublicTracks(), selectedGenre);
                if (!string.IsNullOrEmpty(selectedCollege))
                    filteredTracks = filteredTracks.Where(track => track.College == selectedCollege);
                ReleaseType? selectedReleaseType = null;
                if (!string.IsNullOrEmpty(selectedType)
                    && Enum.TryParse<ReleaseType>(selectedType, true, out var filterType)
                    && Enum.IsDefined(filterType))
                {
                    selectedReleaseType = filterType;
                    filteredTracks = filteredTracks.Where(track => track.Release != null && track.Release.ReleaseType == filterType);
                }
                else
                {
                    selectedType = string.Empty;
                }
                title = FilterTitle(selectedCollege, selectedGenre);
                if (selectedReleaseType is { } releaseTypeFilter)
                    title += $" · {ReleaseTypeTitle(releaseTypeFilter)}";
                label = "COLLECTION";
                tracks = await ProjectTracks(filteredTracks.OrderByDescending(track => track.FirstPublishedAt ?? track.UploadedAt).ThenBy(track => track.Id), userId, skip)
                    .ToListAsync();
                break;

            case "unplayed":
                title = "Not played yet";
                label = "LIBRARY";
                tracks = await ProjectTracks(PublicTracks().Where(t => !t.Plays.Any(p => p.UserId == userId))
                    .OrderByDescending(t => t.FirstPublishedAt ?? t.UploadedAt).ThenBy(t => t.Id), userId, skip).ToListAsync();
                break;

            case "following":
                title = "From artists you follow";
                label = "LIBRARY";
                tracks = await ProjectTracks(PublicTracks().Where(t => _db.Follows.Any(f => f.UserId == userId
                        && f.ArtistProfileId == t.Uploader!.ArtistProfile!.Id))
                    .OrderByDescending(t => t.FirstPublishedAt ?? t.UploadedAt).ThenBy(t => t.Id), userId, skip).ToListAsync();
                break;

            case "most-played":
                title = "Your most played";
                label = "LIBRARY";
                tracks = await ProjectTracks(PublicTracks().Where(t => t.Plays.Any(p => p.UserId == userId))
                    .OrderByDescending(t => t.Plays.Count(p => p.UserId == userId)).ThenBy(t => t.Id), userId, skip).ToListAsync();
                break;

            case "newest":
                title = "New releases";
                label = "CATALOGUE";
                tracks = await ProjectTracks(PublicTracks()
                    .OrderByDescending(track => track.FirstPublishedAt ?? track.UploadedAt).ThenBy(track => track.Id), userId, skip)
                    .ToListAsync();
                break;

            case "top":
                title = "Charts";
                label = "CATALOGUE";
                tracks = await ProjectTracks(PublicTracks()
                    .OrderByDescending(track => track.PlayCount)
                    .ThenByDescending(track => track.UploadedAt).ThenBy(track => track.Id), userId, skip)
                    .ToListAsync();
                break;

            case "type":
                if (!Enum.TryParse<ReleaseType>(selectedType, true, out var releaseType)
                    || !Enum.IsDefined(releaseType)) return null;
                title = ReleaseTypeTitle(releaseType);
                label = "RELEASE TYPE";
                tracks = await ProjectTracks(PublicTracks()
                    .Where(track => track.Release != null && track.Release.ReleaseType == releaseType)
                    .OrderByDescending(track => track.FirstPublishedAt ?? track.UploadedAt).ThenBy(track => track.Id), userId, skip)
                    .ToListAsync();
                break;

            case "recent":
                title = "Recents";
                label = "HISTORY";
                var recentTracks = await _db.RecentPlaysForUser(userId, allowExplicit)
                    .Skip(skip).Take(MaxTracks + 1)
                    .ToListAsync();
                var recentIds = recentTracks.Select(item => item.TrackId).ToArray();
                var recentItems = await ProjectTracks(PublicTracks().Where(track => recentIds.Contains(track.Id)), userId, 0)
                    .ToListAsync();
                var recentById = recentItems.ToDictionary(track => track.Id);
                tracks = recentTracks.Where(item => recentById.ContainsKey(item.TrackId))
                    .Select(item => recentById[item.TrackId])
                    .ToList();
                break;

            default:
                return null;
        }

        var hasMore = tracks.Count > MaxTracks;
        tracks = tracks.Take(MaxTracks).ToList();
        var queueTrackIds = tracks.Select(track => track.Id).ToArray();
        for (var index = 0; index < tracks.Count; index++)
        {
            tracks[index].Position = skip + index + 1;
            tracks[index].QueueTrackIds = queueTrackIds;
        }

        var durationMinutes = (int)Math.Round(tracks.Sum(track => (double)track.DurationSeconds) / 60d, MidpointRounding.AwayFromZero);
        return new CollectionViewModel
        {
            Page = page,
            HasMore = hasMore,
            Kind = normalizedKind,
            Id = id,
            Label = label,
            Title = title,
            Creator = creator,
            MoreByArtist = moreByArtist,
            Summary = releaseSummary ?? (durationMinutes > 0
                ? $"{tracks.Count} {(tracks.Count == 1 ? "song" : "songs")} · {durationMinutes} min"
                : $"{tracks.Count} {(tracks.Count == 1 ? "song" : "songs")}"),
            College = selectedCollege,
            Genre = selectedGenre,
            Type = selectedType,
            Colleges = Colleges.Filters,
            Genres = await _db.Genres.AsNoTracking().OrderBy(item => item.Name).Select(item => item.Name).ToListAsync(),
            ReleaseTypes = Enum.GetNames<ReleaseType>(),
            Tracks = tracks,
            CanManagePlaylist = canManagePlaylist,
            IsOwnLikes = normalizedKind == "liked" && (string.IsNullOrEmpty(ofUser) || ofUser == userId),
            PlaylistCoverId = playlistCoverId,
            IsPublicPlaylist = publicPlaylist,
            PlaylistDescription = description,
            CanSaveRelease = canSaveRelease,
            ReleaseSaved = releaseSaved,
            ReleaseYear = releaseYear,
            ReleaseCoverId = releaseCoverId,
            ReleaseArtistId = releaseArtistId,
            EmptyMessage = normalizedKind == "liked"
                ? "Nothing here yet. Tap the heart on songs you love and they will show up here."
                : EmptyMessageFor(normalizedKind)
        };
    }

    private static IQueryable<Track> ApplyGenreFilter(IQueryable<Track> tracks, string genre) =>
        string.IsNullOrEmpty(genre)
            ? tracks
            : tracks.Where(track => track.Genre == genre
                || track.TrackGenres.Any(link => link.CustomName == genre || link.Genre.Name == genre));

    private IQueryable<CollectionTrackViewModel> ProjectTracks(IQueryable<Track> tracks, string userId, int skip) =>
        tracks.Skip(skip).Take(MaxTracks + 1).Select(track => new CollectionTrackViewModel
        {
            Id = track.Id,
            Title = track.Title,
            ArtistName = track.Uploader!.ArtistProfile!.StageName,
            ArtistId = track.UploaderId,
            FeaturedArtists = track.FeaturedArtists,
            Album = track.Release != null ? track.Release.Title : string.Empty,
            ReleaseId = track.ReleaseId,
            College = track.College,
            Genre = track.Genre,
            Plays = track.PlayCount,
            DurationSeconds = track.DurationSeconds,
            LikeCount = track.Likes.Count(),
            LikedByMe = track.Likes.Any(like => like.UserId == userId),
            HasCover = track.CoverImagePath != null
        });

    public static string ReleaseTypeLabel(ReleaseType type, string? customName) =>
        type == ReleaseType.Others && !string.IsNullOrWhiteSpace(customName) ? customName : ReleaseTypeLabel(type);

    private static string ReleaseTypeTitle(ReleaseType releaseType) => releaseType switch
    {
        ReleaseType.EP => "EP releases",
        ReleaseType.Others => "Other releases",
        _ => $"{ReleaseTypeLabel(releaseType)} releases"
    };

    public static string ReleaseTypeLabel(ReleaseType releaseType) => releaseType switch
    {
        ReleaseType.LiveAlbum => "Live album",
        ReleaseType.SoundtrackScore => "Soundtrack / score",
        ReleaseType.SpokenWord => "Spoken word",
        _ => releaseType.ToString()
    };

    private static string FilterTitle(string college, string genre) => (college, genre) switch
    {
        (not "", not "") => $"{college} · {genre}",
        (not "", "") => college,
        ("", not "") => genre,
        _ => "All songs"
    };

    private static string EmptyMessageFor(string kind) => kind switch
    {
        "playlist" => "This playlist has no public songs yet.",
        "release" => "This release has no public songs yet.",
        "filter" => "No songs match these filters yet.",
        "newest" => "No new releases yet.",
        "top" => "No charts yet. Play some tracks first.",
        "type" => "No releases of this type yet.",
        "recent" => "No recently played songs yet.",
        _ => "No songs in this collection yet."
    };
}

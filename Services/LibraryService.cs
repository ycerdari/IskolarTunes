using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record LibraryCreateResult(bool Success, string Message);

public sealed class LibraryService
{
    private const int MaxItems = 60;
    private const int MaxNameLength = 40;
    private const int MaxQueryLength = 100;
    private static readonly string[] Filters = ["all", "playlists", "albums", "singles", "extended-plays", "mixtapes", "artists"];
    private static readonly string[] Sorts = ["recents", "recently-added", "release-date", "alphabetical", "creator"];
    private static readonly string[] Views = ["default-list", "compact-list", "compact-grid", "default-grid"];

    private readonly ApplicationDbContext _db;
    private readonly UserSettingsService _settings;

    public LibraryService(ApplicationDbContext db, UserSettingsService settings)
    {
        _db = db;
        _settings = settings;
    }

    public async Task<LibraryViewModel> GetItemsAsync(
        string userId,
        string? filter,
        string? sort,
        string? view,
        string? query, int page = 1)
    {
        var skip = (page - 1) * MaxItems;
        var settings = await _settings.GetAllAsync(userId);
        var allowExplicit = settings.GetValueOrDefault("expl") != "0";
        var selectedFilter = Normalize(filter, Filters, "all");
        var selectedSort = Normalize(sort, Sorts, ResolveDefaultSort(settings));
        var selectedView = Normalize(view, Views, settings.GetValueOrDefault("libv") == "0" ? "default-grid" : "default-list");
        var search = string.IsNullOrWhiteSpace(query) ? string.Empty : query.Trim();
        if (search.Length > MaxQueryLength) search = search[..MaxQueryLength];
        var pattern = search.Length == 0 ? null : ToLikePattern(search);
        var coverIds = _db.Tracks.AsNoTracking().PublicTracks(allowExplicit)
            .Where(track => track.CoverImagePath != null).Select(track => track.Id);
        var includePlaylists = selectedFilter is "all" or "playlists";
        var includeReleases = selectedFilter is "all" or "albums" or "singles" or "extended-plays" or "mixtapes";
        // StageName has a dedicated uniqueness collation. Match the other text columns
        // only in the mixed SQL projection, leaving artist identity rules unchanged.
        var normalizeStageName = selectedFilter == "all" && _db.Database.IsSqlServer();
        // Compose one UNION ALL before ordering and paging. Only one page crosses the connection.
        IQueryable<LibraryItemViewModel>? combined = null;
        void IncludeItems(IQueryable<LibraryItemViewModel> source) =>
            combined = combined == null ? source : combined.Concat(source);
        int likedCount = 0;
        var likedTracks = new List<LikedTrackViewModel>();

        if (includePlaylists)
        {
            var playlistsQuery = _db.Playlists.AsNoTracking().Where(playlist => playlist.OwnerId == userId);
            if (pattern is not null)
            {
                playlistsQuery = playlistsQuery.Where(playlist =>
                    EF.Functions.Like(playlist.Name, pattern, "\\")
                    || EF.Functions.Like(playlist.Owner!.FullName, pattern, "\\"));
            }

            IncludeItems(playlistsQuery.Select(playlist => new LibraryItemViewModel
            {
                Id = playlist.Id,
                Kind = LibraryItemKind.Playlist,
                Name = playlist.Name,
                Creator = playlist.Owner!.FullName,
                Count = playlist.PlaylistTracks.Count(link => link.Track != null
                    && link.Track.Visibility == TrackVisibility.Public
                    && (allowExplicit || !link.Track.IsExplicit)
                    && link.Track.Uploader!.ArtistProfile != null
                    && link.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved),
                AddedAt = playlist.CreatedAt,
                ActivityAt = playlist.PlaylistTracks.SelectMany(link => link.Track!.Plays
                    .Where(play => play.UserId == userId).Select(play => (DateTime?)play.PlayedAt)).Max() ?? playlist.CreatedAt,
                ReleaseYear = null,
                CoverTrackId = playlist.PlaylistTracks
                    .Where(link => coverIds.Contains(link.TrackId))
                    .OrderBy(link => link.Position).ThenBy(link => link.TrackId)
                    .Select(link => (int?)link.TrackId).FirstOrDefault(),
                HasPortrait = default,
                IsPublicPlaylist = playlist.IsPublic,
                IsSavedArtist = default,
                IsFollowedArtist = default,
                ArtistUserId = default
            }));

            var foldersQuery = _db.Folders.AsNoTracking().Where(folder => folder.OwnerId == userId);
            if (pattern is not null)
            {
                foldersQuery = foldersQuery.Where(folder =>
                    EF.Functions.Like(folder.Name, pattern, "\\")
                    || EF.Functions.Like(folder.Owner!.FullName, pattern, "\\"));
            }

            IncludeItems(foldersQuery.Select(folder => new LibraryItemViewModel
            {
                Id = folder.Id,
                Kind = LibraryItemKind.Folder,
                Name = folder.Name,
                Creator = folder.Owner!.FullName,
                Count = folder.Items.Count,
                AddedAt = folder.CreatedAt,
                ActivityAt = folder.Items.Select(item => (DateTime?)item.AddedAt).Max() ?? folder.CreatedAt,
                ReleaseYear = null,
                CoverTrackId = default,
                HasPortrait = default,
                IsPublicPlaylist = default,
                IsSavedArtist = default,
                IsFollowedArtist = default,
                ArtistUserId = default
            }));

            var likes = PublicLikes(userId, allowExplicit);
            var summary = await _db.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new
                {
                    u.FullName,
                    Count = likes.Count(),
                    Latest = likes.Max(like => (DateTime?)like.LikedAt)
                }).SingleOrDefaultAsync();
            if (summary != null && (search.Length == 0
                || "Liked songs".Contains(search, StringComparison.OrdinalIgnoreCase)
                || summary.FullName.Contains(search, StringComparison.OrdinalIgnoreCase)))
            {
                likedCount = summary.Count;
                var latestLike = summary.Latest ?? DateTime.MinValue;
                IncludeItems(_db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new LibraryItemViewModel
                {
                    Id = 0,
                    Kind = LibraryItemKind.LikedSongs,
                    Name = "Liked songs",
                    Creator = u.FullName,
                    Count = likedCount,
                    AddedAt = latestLike,
                    ActivityAt = latestLike,
                    ReleaseYear = default,
                    CoverTrackId = default,
                    HasPortrait = default,
                    IsPublicPlaylist = default,
                    IsSavedArtist = default,
                    IsFollowedArtist = default,
                    ArtistUserId = default
                }));

                if (page == 1 && search.Length == 0)
                {
                    likedTracks = await likes
                        .OrderByDescending(like => like.LikedAt).ThenBy(like => like.TrackId)
                        .Take(MaxItems)
                        .Select(like => new LikedTrackViewModel
                        {
                            Id = like.Track!.Id,
                            Title = like.Track.Title,
                            ArtistName = like.Track.Uploader!.ArtistProfile!.StageName,
                            College = like.Track.College,
                            DurationSeconds = like.Track.DurationSeconds,
                            HasCover = like.Track.CoverImagePath != null
                        })
                        .ToListAsync();
                    var queueIds = likedTracks.Select(track => track.Id).ToArray();
                    foreach (var track in likedTracks) track.QueueTrackIds = queueIds;
                }
            }
        }

        if (includeReleases)
        {
            var savedReleases = _db.LibrarySavedReleases.AsNoTracking()
                .Where(item => item.UserId == userId
                    && item.Release != null
                    && item.Release.Tracks.Any(track => track.Visibility == TrackVisibility.Public
                        && (allowExplicit || !track.IsExplicit)
                        && track.Uploader != null && track.Uploader.ArtistProfile != null
                        && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved));
            if (selectedFilter != "all")
            {
                var releaseType = selectedFilter switch
                {
                    "albums" => ReleaseType.Album,
                    "singles" => ReleaseType.Single,
                    "extended-plays" => ReleaseType.EP,
                    _ => ReleaseType.Mixtape
                };
                savedReleases = savedReleases.Where(item => item.Release!.ReleaseType == releaseType);
            }
            if (pattern is not null)
                savedReleases = savedReleases.Where(item => EF.Functions.Like(item.Release!.Title, pattern, "\\")
                    || EF.Functions.Like(item.Release.Owner!.ArtistProfile!.StageName, pattern, "\\"));

            IncludeItems(savedReleases.Select(item => new LibraryItemViewModel
            {
                Id = item.ReleaseId,
                Kind = item.Release!.ReleaseType == ReleaseType.Album ? LibraryItemKind.Album
                    : item.Release.ReleaseType == ReleaseType.Single ? LibraryItemKind.Single
                    : item.Release.ReleaseType == ReleaseType.EP ? LibraryItemKind.ExtendedPlay : LibraryItemKind.Mixtape,
                Name = item.Release.Title,
                Creator = normalizeStageName
                    ? EF.Functions.Collate(item.Release.Owner!.ArtistProfile!.StageName, "DATABASE_DEFAULT")
                    : item.Release.Owner!.ArtistProfile!.StageName,
                Count = item.Release.Tracks.Count(track => track.Visibility == TrackVisibility.Public
                    && (allowExplicit || !track.IsExplicit)
                    && track.Uploader != null && track.Uploader.ArtistProfile != null
                    && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved),
                AddedAt = item.SavedAt,
                ActivityAt = item.Release.Tracks.SelectMany(track => track.Plays
                    .Where(play => play.UserId == userId).Select(play => (DateTime?)play.PlayedAt)).Max() ?? item.SavedAt,
                ReleaseYear = item.Release.Year,
                CoverTrackId = item.Release.Tracks
                    .Where(track => coverIds.Contains(track.Id))
                    .OrderBy(track => track.Id).Select(track => (int?)track.Id).FirstOrDefault(),
                HasPortrait = default,
                IsPublicPlaylist = default,
                IsSavedArtist = default,
                IsFollowedArtist = default,
                ArtistUserId = default
            }));
        }

        if (selectedFilter is "all" or "artists")
        {
            var bookmarks = _db.LibrarySavedArtists.Where(save => save.UserId == userId);
            var follows = _db.Follows.Where(follow => follow.UserId == userId);
            var artists = _db.ArtistProfiles.AsNoTracking().Where(artist => artist.Status == ArtistStatus.Approved
                && (bookmarks.Any(save => save.ArtistProfileId == artist.Id) || follows.Any(follow => follow.ArtistProfileId == artist.Id)));
            // Use the same profile and field visibility as the artist page, including in search results.
            var visibleArtists = artists.Select(artist => new
            {
                Artist = artist,
                College = (artist.User.PublicFields & ProfileField.College) == ProfileField.College
                    && (artist.UserId == userId || !_db.UserSettings.Any(setting => setting.UserId == artist.UserId
                        && setting.Key == "vis" && setting.Value == "1"))
                    ? artist.User.College : null
            });
            if (pattern is not null)
                visibleArtists = visibleArtists.Where(item => EF.Functions.Like(item.Artist.StageName, pattern, "\\")
                    || (item.College != null && EF.Functions.Like(item.College, pattern, "\\")));

            var publicTracks = _db.Tracks.PublicTracks(allowExplicit);
            var artistItems = from item in visibleArtists
                              let artist = item.Artist
                              let saved = bookmarks.Where(save => save.ArtistProfileId == artist.Id)
                                  .Select(save => (DateTime?)save.SavedAt).FirstOrDefault()
                              let followed = follows.Where(follow => follow.ArtistProfileId == artist.Id)
                                  .Select(follow => (DateTime?)follow.CreatedAt).FirstOrDefault()
                              let added = saved ?? followed ?? DateTime.MinValue
                              select new LibraryItemViewModel
                              {
                                  Id = artist.Id,
                                  Kind = LibraryItemKind.Artist,
                                  Name = normalizeStageName
                                      ? EF.Functions.Collate(artist.StageName, "DATABASE_DEFAULT")
                                      : artist.StageName,
                                  Creator = item.College ?? string.Empty,
                                  Count = publicTracks.Count(track => track.UploaderId == artist.UserId),
                                  AddedAt = added,
                                  ActivityAt = publicTracks.Where(track => track.UploaderId == artist.UserId)
                                                        .SelectMany(track => track.Plays.Where(play => play.UserId == userId)
                                                        .Select(play => (DateTime?)play.PlayedAt)).Max() ?? added,
                                  ReleaseYear = null,
                                  CoverTrackId = default,
                                  HasPortrait = artist.ProfilePhotoPath != null,
                                  IsPublicPlaylist = default,
                                  IsSavedArtist = saved != null,
                                  IsFollowedArtist = followed != null,
                                  ArtistUserId = artist.UserId
                              };
            IncludeItems(artistItems);
        }

        var likedFirst = settings.GetValueOrDefault("favfirst") == "1";
        var ordered = combined!.OrderByDescending(i => likedFirst && i.Kind == LibraryItemKind.LikedSongs);
        ordered = selectedSort switch
        {
            "alphabetical" => ordered,
            "creator" => ordered.ThenBy(i => i.Creator),
            "recents" => ordered.ThenByDescending(i => i.ActivityAt),
            "release-date" => ordered.ThenByDescending(i => i.ReleaseYear ?? 0),
            _ => ordered.ThenByDescending(i => i.AddedAt)
        };
        var items = await ordered.ThenBy(i => i.Name).ThenBy(i => i.Id).ThenBy(i => i.Kind)
            .Skip(skip).Take(MaxItems + 1).ToListAsync();

        return new LibraryViewModel
        {
            Items = items.Take(MaxItems).ToList(),
            Page = page,
            HasMore = items.Count > MaxItems,
            LikedCount = likedCount,
            LikedTracks = likedTracks,
            Filter = selectedFilter,
            Sort = selectedSort,
            View = selectedView,
            Query = search,
            LikedFirst = likedFirst
        };
    }

    public async Task<LibraryCreateResult> CreatePlaylistAsync(string userId, string? name)
    {
        var normalizedName = NormalizeName(name);
        if (normalizedName is null)
            return new LibraryCreateResult(false, "Enter a playlist name with 1 to 40 characters.");

        _db.Playlists.Add(new Playlist { Name = normalizedName, OwnerId = userId, IsPublic = false });
        await _db.SaveChangesAsync();
        return new LibraryCreateResult(true, "Playlist created.");
    }

    public async Task<LibraryCreateResult> CreateFolderAsync(string userId, string? name)
    {
        var normalizedName = NormalizeName(name);
        if (normalizedName is null)
            return new LibraryCreateResult(false, "Enter a folder name with 1 to 40 characters.");

        _db.Folders.Add(new Folder { Name = normalizedName, OwnerId = userId });
        await _db.SaveChangesAsync();
        return new LibraryCreateResult(true, "Folder created.");
    }

    // Keep text with different SQL collations in separate columns. Only format
    // the bounded page in the final projection, after filtering and pagination.
    private static string FolderCreator(string? artist, string? owner, string? releaseArtist) =>
        artist ?? owner ?? releaseArtist ?? string.Empty;

    private static string FolderTrackLabel(string title, string artist) => $"Track · {title} — {artist}";

    public async Task<LibraryFolderViewModel?> GetFolderAsync(string userId, int folderId,
        int page = 1, int choices = 1, string? find = null)
    {
        var folder = await _db.Folders.AsNoTracking()
            .Where(item => item.Id == folderId && item.OwnerId == userId)
            .Select(item => new { item.Id, item.Name })
            .SingleOrDefaultAsync();
        if (folder is null) return null;

        var allowExplicit = await _settings.AllowsExplicitAsync(userId);
        var items = await _db.FolderItems.AsNoTracking()
            .Where(item => item.FolderId == folderId
                && (item.TrackId != null && item.Track != null && item.Track.Visibility == TrackVisibility.Public
                    && (allowExplicit || !item.Track.IsExplicit)
                    && item.Track.Uploader != null && item.Track.Uploader.ArtistProfile != null
                    && item.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved
                    || item.PlaylistId != null && item.Playlist != null && item.Playlist.OwnerId == userId
                    || item.ReleaseId != null && item.Release != null && item.Release.Tracks.Any(track => track.Visibility == TrackVisibility.Public
                        && (allowExplicit || !track.IsExplicit)
                        && track.Uploader != null && track.Uploader.ArtistProfile != null
                        && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)))
            .OrderBy(item => item.AddedAt).ThenBy(item => item.Id)
            .Skip((page - 1) * MaxItems).Take(MaxItems + 1)
            .Select(item => new LibraryFolderEntryViewModel
            {
                Id = item.Id,
                Kind = item.TrackId != null ? "Track" : item.PlaylistId != null ? "Playlist" : "Release",
                Name = item.TrackId != null ? item.Track!.Title : item.PlaylistId != null ? item.Playlist!.Name : item.Release!.Title,
                Creator = FolderCreator(item.Track!.Uploader!.ArtistProfile!.StageName,
                    item.Playlist!.Owner!.FullName, item.Release!.Owner!.ArtistProfile!.StageName),
                TrackId = item.TrackId,
                PlaylistId = item.PlaylistId,
                ReleaseId = item.ReleaseId,
                ArtistName = item.TrackId != null ? item.Track!.Uploader!.ArtistProfile!.StageName : null,
                Genre = item.TrackId != null ? item.Track!.Genre : null,
                College = item.TrackId != null ? item.Track!.College : null,
                DurationSeconds = item.TrackId != null ? item.Track!.DurationSeconds : 0,
                HasCover = item.TrackId != null && item.Track!.CoverImagePath != null
            }).ToListAsync();
        var hasMore = items.Count > MaxItems;
        if (hasMore) items.RemoveAt(MaxItems);
        var trackQueueIds = items.Where(item => item.TrackId.HasValue)
            .Select(item => item.TrackId!.Value)
            .ToArray();
        foreach (var item in items.Where(item => item.TrackId.HasValue))
            item.QueueTrackIds = trackQueueIds;

        var options = new List<LibraryFolderEntryOption>();
        var search = find?.Trim() ?? "";
        var offset = (choices - 1) * MaxItems;
        var more = false;
        void AddChoices(List<LibraryFolderEntryOption> group)
        {
            more |= group.Count > MaxItems;
            options.AddRange(group.Take(MaxItems));
        }
        AddChoices(await PublicTracks(allowExplicit)
            .Where(track => ! _db.FolderItems.Any(item => item.FolderId == folderId && item.TrackId == track.Id))
            .Where(t => search == "" || t.Title.Contains(search) || t.Uploader!.ArtistProfile!.StageName.Contains(search))
            .OrderBy(track => track.Title).ThenBy(t => t.Id).Skip(offset).Take(MaxItems + 1)
            .Select(track => new LibraryFolderEntryOption
            {
                Value = "track:" + track.Id,
                Label = FolderTrackLabel(track.Title, track.Uploader!.ArtistProfile!.StageName)
            }).ToListAsync());
        AddChoices(await _db.Playlists.AsNoTracking()
            .Where(playlist => playlist.OwnerId == userId
                && !_db.FolderItems.Any(item => item.FolderId == folderId && item.PlaylistId == playlist.Id))
            .Where(p => search == "" || p.Name.Contains(search))
            .OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(offset).Take(MaxItems + 1)
            .Select(playlist => new LibraryFolderEntryOption
            {
                Value = "playlist:" + playlist.Id,
                Label = "Playlist · " + playlist.Name
            }).ToListAsync());
        AddChoices(await _db.Releases.AsNoTracking()
            .Where(release => release.Tracks.Any(track => track.Visibility == TrackVisibility.Public
                && (allowExplicit || !track.IsExplicit)
                && track.Uploader != null && track.Uploader.ArtistProfile != null
                && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)
                && !_db.FolderItems.Any(item => item.FolderId == folderId && item.ReleaseId == release.Id))
            .Where(r => search == "" || r.Title.Contains(search))
            .OrderBy(r => r.Title).ThenBy(r => r.Id).Skip(offset).Take(MaxItems + 1)
            .Select(release => new LibraryFolderEntryOption
            {
                Value = "release:" + release.Id,
                Label = release.ReleaseType + " · " + release.Title
            }).ToListAsync());

        return new LibraryFolderViewModel
        {
            Id = folder.Id, Name = folder.Name, Items = items, Options = options,
            Page = page, HasMore = hasMore, ChoicePage = choices, MoreChoices = more, Find = search
        };
    }

    public async Task<LibraryCreateResult> AddFolderItemAsync(string userId, int folderId, string? itemKey)
    {
        if (!await _db.Folders.AnyAsync(folder => folder.Id == folderId && folder.OwnerId == userId))
            return new LibraryCreateResult(false, "Folder not found.");

        var parts = itemKey?.Split(':', 2, StringSplitOptions.TrimEntries);
        if (parts is not { Length: 2 } || !int.TryParse(parts[1], out var itemId) || itemId <= 0)
            return new LibraryCreateResult(false, "Choose an item to add.");

        var entry = new FolderItem { FolderId = folderId };
        switch (parts[0])
        {
            case "track":
                if (!await PublicTracks(await _settings.AllowsExplicitAsync(userId)).AnyAsync(track => track.Id == itemId))
                    return new LibraryCreateResult(false, "That item is not available to add.");
                entry.TrackId = itemId;
                break;
            case "playlist":
                if (!await _db.Playlists.AnyAsync(playlist => playlist.Id == itemId && playlist.OwnerId == userId))
                    return new LibraryCreateResult(false, "That item is not available to add.");
                entry.PlaylistId = itemId;
                break;
            case "release":
                if (!await _db.Releases.AnyAsync(release => release.Id == itemId && release.Tracks.Any(track => track.Visibility == TrackVisibility.Public
                    && track.Uploader != null && track.Uploader.ArtistProfile != null
                    && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)))
                    return new LibraryCreateResult(false, "That item is not available to add.");
                entry.ReleaseId = itemId;
                break;
            default:
                return new LibraryCreateResult(false, "That item is not available to add.");
        }

        if (await _db.FolderItems.AnyAsync(item => item.FolderId == folderId
            && (entry.TrackId != null && item.TrackId == entry.TrackId
                || entry.PlaylistId != null && item.PlaylistId == entry.PlaylistId
                || entry.ReleaseId != null && item.ReleaseId == entry.ReleaseId)))
            return new LibraryCreateResult(false, "That item is already in this folder.");

        _db.FolderItems.Add(entry);
        await _db.SaveChangesAsync();
        return new LibraryCreateResult(true, "Added to folder.");
    }

    public async Task<LibraryCreateResult> RemoveFolderItemAsync(string userId, int folderId, int itemId)
    {
        var item = await _db.FolderItems
            .SingleOrDefaultAsync(entry => entry.Id == itemId && entry.FolderId == folderId && entry.Folder!.OwnerId == userId);
        if (item is null) return new LibraryCreateResult(false, "Folder item not found.");
        _db.FolderItems.Remove(item);
        await _db.SaveChangesAsync();
        return new LibraryCreateResult(true, "Removed from folder.");
    }

    public async Task<LibraryCreateResult> DeleteFolderAsync(string userId, int folderId)
    {
        var folder = await _db.Folders
            .SingleOrDefaultAsync(item => item.Id == folderId && item.OwnerId == userId);
        if (folder is null)
            return new LibraryCreateResult(false, "Folder not found.");

        await using var transaction = await _db.Database.BeginTransactionAsync();
        await _db.FolderItems.Where(item => item.FolderId == folderId).ExecuteDeleteAsync();
        _db.Folders.Remove(folder);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new LibraryCreateResult(true, "Folder deleted. Playlists remain in your library.");
    }

    public async Task<LibraryCreateResult> SaveReleaseAsync(string userId, int releaseId, bool save)
    {
        var entry = await _db.LibrarySavedReleases.FindAsync(userId, releaseId);
        if (save)
        {
            if (!await _db.Releases.AnyAsync(release => release.Id == releaseId
                && (release.ReleaseType == ReleaseType.Album || release.ReleaseType == ReleaseType.Single
                    || release.ReleaseType == ReleaseType.EP || release.ReleaseType == ReleaseType.Mixtape)
                && release.Tracks.Any(track => track.Visibility == TrackVisibility.Public
                    && track.Uploader != null && track.Uploader.ArtistProfile != null
                    && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)))
                return new LibraryCreateResult(false, "Release not found.");
            if (entry is null) _db.LibrarySavedReleases.Add(new LibrarySavedRelease { UserId = userId, ReleaseId = releaseId });
        }
        else if (entry is not null)
        {
            _db.LibrarySavedReleases.Remove(entry);
        }

        await _db.SaveChangesAsync();
        return new LibraryCreateResult(true, save ? "Saved to your library." : "Removed from your library.");
    }

    public async Task<LibraryCreateResult> SaveArtistAsync(string userId, int artistProfileId, bool save)
    {
        var entry = await _db.LibrarySavedArtists.FindAsync(userId, artistProfileId);
        if (save)
        {
            if (!await _db.ArtistProfiles.AnyAsync(profile => profile.Id == artistProfileId && profile.Status == ArtistStatus.Approved))
                return new LibraryCreateResult(false, "Artist not found.");
            if (entry is null) _db.LibrarySavedArtists.Add(new LibrarySavedArtist { UserId = userId, ArtistProfileId = artistProfileId });
        }
        else if (entry is not null)
        {
            _db.LibrarySavedArtists.Remove(entry);
        }

        await _db.SaveChangesAsync();
        return new LibraryCreateResult(true, save ? "Artist saved to your library." : "Artist removed from your library.");
    }

    public Task<bool> IsArtistSavedAsync(string userId, int artistProfileId) => _db.LibrarySavedArtists
        .AnyAsync(item => item.UserId == userId && item.ArtistProfileId == artistProfileId);

    private IQueryable<Track> PublicTracks(bool allowExplicit = true) =>
        _db.Tracks.AsNoTracking().PublicTracks(allowExplicit);

    private IQueryable<TrackLike> PublicLikes(string userId, bool allowExplicit = true) => _db.TrackLikes.AsNoTracking()
        .Where(like => like.UserId == userId
            && like.Track != null
            && like.Track.Visibility == TrackVisibility.Public
            && (allowExplicit || !like.Track.IsExplicit)
            && like.Track.Uploader!.ArtistProfile != null
            && like.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved);

    private static string ResolveDefaultSort(IReadOnlyDictionary<string, string> settings) =>
        settings.GetValueOrDefault("sort") switch
        {
            "1" => "alphabetical",
            "2" => "creator",
            _ => "recents"
        };

    private static string Normalize(string? value, IReadOnlyCollection<string> allowed, string fallback)
    {
        var normalized = value?.Trim().ToLowerInvariant();
        return normalized is not null && allowed.Contains(normalized) ? normalized : fallback;
    }

    private static string? NormalizeName(string? name)
    {
        var normalized = name?.Trim();
        return string.IsNullOrEmpty(normalized) || normalized.Length > MaxNameLength ? null : normalized;
    }

    private static string ToLikePattern(string value)
    {
        var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal);
        return $"%{escaped}%";
    }
}

namespace IskolarTunes.ViewModels;

public enum LibraryItemKind
{
    LikedSongs,
    Playlist,
    Folder,
    Album,
    Single,
    ExtendedPlay,
    Mixtape,
    Artist
}

public sealed class LikedTrackViewModel
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ArtistName { get; init; } = string.Empty;
    public string? College { get; init; }
    public int DurationSeconds { get; init; }
    public bool HasCover { get; init; }
    public IReadOnlyList<int> QueueTrackIds { get; set; } = [];
}

public sealed class LibraryItemViewModel
{
    public int Id { get; init; }
    public LibraryItemKind Kind { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Creator { get; init; } = string.Empty;
    public int Count { get; init; }
    public DateTime AddedAt { get; init; }
    public DateTime ActivityAt { get; init; }
    public int? ReleaseYear { get; init; }
    public int? CoverTrackId { get; init; }
    public bool HasPortrait { get; init; }
    public bool IsPublicPlaylist { get; init; }
    public bool IsSavedArtist { get; init; }
    public bool IsFollowedArtist { get; init; }
    public string? ArtistUserId { get; init; }

    public string KindLabel => Kind switch
    {
        LibraryItemKind.LikedSongs => "Playlist",
        LibraryItemKind.Playlist => "Playlist",
        LibraryItemKind.Folder => "Folder",
        LibraryItemKind.Album => "Album",
        LibraryItemKind.Single => "Single",
        LibraryItemKind.ExtendedPlay => "Extended play",
        LibraryItemKind.Mixtape => "Mixtape",
        LibraryItemKind.Artist => "Artist",
        _ => "Collection"
    };
}

public sealed class LibraryViewModel
{
    public IReadOnlyList<LibraryItemViewModel> Items { get; init; } = [];
    public IReadOnlyList<LikedTrackViewModel> LikedTracks { get; init; } = [];
    public string Filter { get; init; } = "all";
    public string Sort { get; init; } = "recents";
    public string View { get; init; } = "default-list";
    public string Query { get; init; } = string.Empty;
    public int LikedCount { get; init; }
    public bool LikedFirst { get; init; }
    public int Page { get; init; } = 1;
    public bool HasMore { get; init; }
    public int ResultCount => Items.Count;
}

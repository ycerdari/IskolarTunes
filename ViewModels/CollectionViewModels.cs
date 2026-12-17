namespace IskolarTunes.ViewModels;

public sealed class CollectionTrackViewModel
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ArtistId { get; init; } = string.Empty;
    public string? FeaturedArtists { get; init; }
    public string ArtistName { get; init; } = string.Empty;
    public string Album { get; init; } = string.Empty;
    public int? ReleaseId { get; init; }
    public string? Genre { get; init; }
    public int Plays { get; init; }
    public string? College { get; init; }
    public int DurationSeconds { get; init; }
    public int LikeCount { get; init; }
    public bool LikedByMe { get; init; }
    public bool HasCover { get; init; }
    public int Position { get; set; }
    public IReadOnlyList<int> QueueTrackIds { get; set; } = [];
}

public sealed class CollectionViewModel
{
    public int Page { get; init; }
    public bool HasMore { get; init; }
    public string Kind { get; init; } = string.Empty;
    public int? Id { get; init; }
    public string Label { get; init; } = "COLLECTION";
    public string Title { get; init; } = string.Empty;
    public string Creator { get; init; } = string.Empty;
    public int? PlaylistCoverId { get; init; }
    public bool IsPublicPlaylist { get; init; }
    public string? PlaylistDescription { get; init; }
    public bool IsOwnLikes { get; init; }
    public IReadOnlyList<ArtistReleaseViewModel> MoreByArtist { get; init; } = [];
    public int? ReleaseYear { get; init; }
    public int? ReleaseCoverId { get; init; }
    public string? ReleaseArtistId { get; init; }
    public string Summary { get; init; } = string.Empty;
    public string College { get; init; } = string.Empty;
    public string Genre { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public IReadOnlyList<string> Colleges { get; init; } = [];
    public IReadOnlyList<string> Genres { get; init; } = [];
    public IReadOnlyList<string> ReleaseTypes { get; init; } = [];
    public IReadOnlyList<CollectionTrackViewModel> Tracks { get; init; } = [];
    public bool CanManagePlaylist { get; init; }
    public bool CanSaveRelease { get; init; }
    public bool ReleaseSaved { get; init; }
    public string EmptyMessage { get; init; } = "No songs in this collection yet.";
}

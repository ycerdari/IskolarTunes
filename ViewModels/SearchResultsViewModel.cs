using IskolarTunes.Models;

namespace IskolarTunes.ViewModels;

public sealed class SearchResultsViewModel
{
    public string Query { get; set; } = string.Empty;
    public string Type { get; set; } = "all";
    public string Sort { get; set; } = "popular";
    public int Page { get; init; } = 1;
    public bool HasMore { get; set; }
    public bool SongsHaveMore { get; set; }
    public List<string> Suggestions { get; set; } = [];
    public int TotalCount { get; set; }
    public List<SearchTrackResultViewModel> Songs { get; set; } = new();
    public List<SearchReleaseResultViewModel> Releases { get; set; } = new();
    public List<SearchArtistResultViewModel> Artists { get; set; } = new();
    public List<SearchPlaylistResultViewModel> Playlists { get; set; } = new();
    public List<SearchGenreResultViewModel> Genres { get; set; } = new();
}

public sealed class SearchTrackResultViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ArtistId { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;
    public string? College { get; set; }
    public int DurationSeconds { get; set; }
    public string? Genre { get; set; }
    public bool HasCover { get; set; }
    public int PlayCount { get; set; }
    public int LikeCount { get; set; }
    public bool LikedByMe { get; set; }
}

public sealed class SearchReleaseResultViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public ReleaseType Type { get; set; }
    public int Year { get; set; }
    public string ArtistId { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;
}

public sealed class SearchArtistResultViewModel
{
    public string UserId { get; set; } = string.Empty;
    public string StageName { get; set; } = string.Empty;
    public string? College { get; set; }
}

public sealed class SearchPlaylistResultViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CreatorName { get; set; } = string.Empty;
    public int TrackCount { get; set; }
}

public sealed class SearchGenreResultViewModel
{
    public string Name { get; set; } = string.Empty;
}

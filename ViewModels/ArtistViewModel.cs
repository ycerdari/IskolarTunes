namespace IskolarTunes.ViewModels;

public class ArtistTrackViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Genre { get; set; }
    public bool HasCover { get; set; }
    public int PlayCount { get; set; }
    public int DurationSeconds { get; set; }
    public string College { get; set; } = string.Empty;
    public int LikeCount { get; set; }
}

public sealed record ArtistReleaseViewModel(int Id, string Title, int Year, int? CoverTrackId,
    IskolarTunes.Models.ReleaseType ReleaseType = default, string? CustomTypeName = null);

public sealed record ArtistPlaylistCard(int Id, string Name, int? CoverTrackId);
public sealed record RelatedArtistCard(string Id, string Name, bool HasPhoto);

public class ArtistViewModel
{
    public const int TracksPerPage = 60;
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? College { get; set; }
    public bool IsVerified { get; set; }
    public bool HasProfilePhoto { get; set; }
    public bool IsMe { get; set; }
    public bool IsSavedInLibrary { get; set; }
    public int ArtistProfileId { get; set; }
    public bool AllowsFollows { get; set; }
    public bool IsFollowing { get; set; }
    public int FollowerCount { get; set; }
    public int MonthlyListeners { get; set; }
    public int TrackCount { get; set; }
    public int TrackPage { get; set; } = 1;
    public int LastTrackPage { get; set; } = 1;
    public List<ArtistTrackViewModel> Popular { get; set; } = [];
    public List<ArtistReleaseViewModel> Albums { get; set; } = [];
    public ArtistReleaseViewModel? Spotlight { get; set; }
    public bool IsArtistPick { get; set; }
    public ReleaseType? ReleaseFilter { get; set; }
    public List<ReleaseType> AvailableTypes { get; set; } = [];
    public int ReleasePage { get; set; }
    public int LastReleasePage { get; set; }
    public List<ArtistPlaylistCard> FeaturedOn { get; set; } = [];
    public List<RelatedArtistCard> Related { get; set; } = [];
    public int TotalPlays { get; set; }
    public int TotalLikes { get; set; }
    public List<ArtistTrackViewModel> Tracks { get; set; } = new();

    public PublicProfileViewModel? Profile { get; set; }
}

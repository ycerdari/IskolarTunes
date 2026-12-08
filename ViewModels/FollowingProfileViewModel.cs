namespace IskolarTunes.ViewModels;

public sealed record FollowedArtistLink(string UserId, string StageName);
public sealed record ProfileTileViewModel(
    string Kind, int? Id, string Title, int TrackCount, int ColorSeed, int? CoverTrackId);

public sealed class ProfileRecentTrackViewModel
{
    public int TrackId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;
    public string? College { get; set; }
    public string? Genre { get; set; }
    public int DurationSeconds { get; set; }
    public bool HasCover { get; set; }
    public DateTime PlayedAt { get; set; }
}

public sealed class ListenerProfileViewModel
{
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = "Listener";
    public string Initial { get; set; } = "L";
    public string? College { get; set; }
    public bool IsOwner { get; set; }
    public bool IsPrivate { get; set; }
    public int PublicPlaylistCount { get; set; }
    public int FollowingCount { get; set; }
    public IReadOnlyList<ProfileTileViewModel> Tiles { get; set; } = [];
    public IReadOnlyList<FollowedArtistLink> Following { get; set; } = [];
    public int FollowingPage { get; set; } = 1;
    public bool HasNextFollowingPage { get; set; }
    public bool ShowRecent { get; set; }
    public IReadOnlyList<ProfileRecentTrackViewModel> Recent { get; set; } = [];
}
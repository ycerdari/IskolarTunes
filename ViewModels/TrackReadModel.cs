namespace IskolarTunes.ViewModels;

public sealed record TrackRelease(int Id, string OwnerId, string Title, ReleaseType ReleaseType, string? CustomTypeName);

public sealed class TrackReadModel
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public required string UploaderId { get; init; }
    public required string ArtistName { get; init; }
    public string? Genre { get; init; }
    public bool IsExplicit { get; init; }
    public string? FeaturedArtists { get; init; }
    public int? Plays { get; internal set; }
    public IReadOnlyList<IskolarTunes.Services.LyricLine> Lyrics { get; internal set; } = [];
    public IReadOnlyList<TrackReadModel> Related { get; internal set; } = [];
    public string? Description { get; init; }
    public required string College { get; init; }
    public DateTime UploadedAt { get; init; }
    public int DurationSeconds { get; init; }
    public bool HasCover { get; init; }
    public TrackVisibility Visibility { get; init; }
    public TrackRelease? Release { get; init; }
    public int LikeCount { get; internal set; }
    public bool LikedByMe { get; internal set; }
}

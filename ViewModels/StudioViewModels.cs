using IskolarTunes.Models;

namespace IskolarTunes.ViewModels;

public sealed class StudioDashboardViewModel
{
    public string StageName { get; set; } = string.Empty;
    public int TrackCount { get; set; }
    public int PublicTrackCount { get; set; }
    public long TotalPlays { get; set; }
    public int FollowerCount { get; set; }
    public long TotalLikes { get; set; }
    public int UniqueListeners { get; set; }
    public string? ModerationNotice { get; set; }
    public IReadOnlyList<StudioDay> Days { get; set; } = [];
    public IReadOnlyList<StudioHit> TopTracks { get; set; } = [];
    public IReadOnlyList<StudioRecording> RecentUploads { get; set; } = [];
    public IReadOnlyList<StudioActivityViewModel> RecentActivity { get; set; } = [];
}

public sealed class StudioActivityViewModel
{
    public string TrackTitle { get; set; } = string.Empty;
    public DateTime PlayedAt { get; set; }
}

public sealed class StudioPreviewViewModel
{
    public string Search { get; set; } = string.Empty;
    public int Page { get; set; }
    public bool HasMore { get; set; }
    public IReadOnlyList<TrackReadModel> Tracks { get; set; } = [];
}

public sealed record StudioDay(DateTime Date, long Plays);
public sealed record StudioHit(int Id, string Title, long Plays, int Listeners);
public sealed record StudioDecision(string Title, string? Note);

public sealed record StudioCatalog(string Query, string Status, string Sort, int RequestedPage, int Total)
{
    public const int Size = 20;
    public int Pages => Total == 0 ? 1 : 1 + (Total - 1) / Size;
    public int Page => Math.Clamp(RequestedPage, 1, Pages);
    public int Skip => (Page - 1) * Size;
    public IReadOnlyList<StudioRecording> Items { get; init; } = [];
    public IReadOnlyList<StudioDecision> Decisions { get; init; } = [];
}

public sealed class StudioRecording
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public string? ReleaseTitle { get; init; }
    public string? FeaturedArtists { get; init; }
    public string? Genre { get; init; }
    public string? OriginalFileName { get; init; }
    public required string FileFormat { get; init; }
    public int DurationSeconds { get; init; }
    public bool HasStory { get; init; }
    public bool HasCover { get; init; }
    public bool IsExplicit { get; init; }
    public DateTime UploadedAt { get; init; }
    public TrackVisibility Visibility { get; init; }
    public int PlayCount { get; init; }
    public int Likes { get; init; }
}

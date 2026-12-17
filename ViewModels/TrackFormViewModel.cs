using IskolarTunes.Models;

namespace IskolarTunes.ViewModels;

public class TrackFormViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Genre { get; set; }
    public string? Description { get; set; }
    public string? FeaturedArtists { get; set; }
    public string? ReleaseTitle { get; set; }
    public ReleaseType ReleaseType { get; set; } = ReleaseType.Single;
    public string? CustomReleaseType { get; set; }
    public bool UseExistingRelease { get; set; }
    public int? ExistingReleaseId { get; set; }
    public List<TrackReleaseOptionViewModel> AvailableReleases { get; set; } = [];
    public TrackVisibility Visibility { get; set; } = TrackVisibility.Public;
    public bool IsExplicit { get; set; }
    public bool RightsConfirmed { get; set; }
    public List<int> GenreIds { get; set; } = [];
    public string? CustomGenreName { get; set; }
    public List<TrackGenreOptionViewModel> AvailableGenres { get; set; } = [];
    public List<string> UploadErrors { get; set; } = [];
    public IFormFile? AudioFile { get; set; }
    public IFormFile? CoverImage { get; set; }
    public string? ExistingAudioPath { get; set; }
    public string? ExistingCoverPath { get; set; }
    public string? ExistingOriginalFileName { get; set; }
    public int ExistingDurationSeconds { get; set; }
    public string? ExistingFileFormat { get; set; }
}

public sealed class TrackReleaseOptionViewModel
{
    public int? CoverTrackId { get; set; }
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public ReleaseType ReleaseType { get; set; }
}

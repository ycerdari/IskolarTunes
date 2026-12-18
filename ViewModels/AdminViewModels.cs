using IskolarTunes.Models;

namespace IskolarTunes.ViewModels;

public sealed class PendingArtistViewModel
{
    public int ProfileId { get; init; }
    public string UserId { get; init; } = string.Empty;
    public string StageName { get; init; } = string.Empty;
    public string? Email { get; init; }
    public string? College { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool EmailConfirmed { get; init; }
    public Guid? SubmissionId { get; init; }
    public string? SampleUrl { get; init; }
    public string? Contribution { get; init; }
    public Uri? Sample => ArtistEvidence.SampleLink(SampleUrl);
    public bool HasEvidence => SubmissionId != null && Sample != null
        && Contribution?.Trim().Length is >= 20 and <= 500;
    public bool HasPupEmail => EmailConfirmed &&
        Email?.EndsWith("@pup.edu.ph", StringComparison.OrdinalIgnoreCase) == true;
}

public sealed class AdminArtistsViewModel
{
    public int PageNumber { get; init; }
    public bool HasMore { get; init; }
    public IReadOnlyList<PendingArtistViewModel> Artists { get; init; } = [];
}

public sealed class AdminReportsViewModel
{
    public IReadOnlyList<TakedownReport> TakedownReports { get; init; } = [];
    public IReadOnlyList<DedicationReport> DedicationReports { get; init; } = [];
}

public sealed class SettingsReportViewModel
{
    public IReadOnlyList<TrackReportOptionViewModel> ReportableTracks { get; init; } = [];
}

public sealed class TrackReportOptionViewModel
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ArtistName { get; init; } = string.Empty;
}

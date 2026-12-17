using IskolarTunes.Models;

namespace IskolarTunes.ViewModels;

public sealed class ArtistSettingsPageViewModel
{
    public ArtistSettingsProfileViewModel Profile { get; set; } = new();
    public Dictionary<string, string> Values { get; set; } = new();
    public List<ArtistPickOption> Releases { get; set; } = [];
    public SecurityInfo? Security { get; set; }
    public ArtistStatus Status { get; set; }
    public IReadOnlyList<TrackReportOptionViewModel> ReportableTracks { get; set; } = [];
}

public sealed class ArtistSettingsProfileViewModel
{
    public string StageName { get; set; } = string.Empty;
    public string? College { get; set; }
    public string? Bio { get; set; }
    public int? PickReleaseId { get; set; }
    public string? ProfilePhotoPath { get; set; }
    public IFormFile? ProfilePhoto { get; set; }
    public bool RemoveProfilePhoto { get; set; }
    public List<ArtistSettingsLinkViewModel> Links { get; set; } = [];
}

public sealed class ArtistSettingsLinkViewModel
{
    public string Platform { get; set; } = SocialPlatform.Instagram.ToString();
    public string? Label { get; set; }
    public string Value { get; set; } = string.Empty;
    public bool IsPublic { get; set; }
}

public sealed class ArtistSettingsUpdateInput
{
    public string StageName { get; set; } = string.Empty;
    public string? College { get; set; }
    public string? Bio { get; set; }
    public int? PickReleaseId { get; set; }
    public List<LinkInput> Links { get; set; } = [];
}

public sealed record ArtistPickOption(int Id, string Title, ReleaseType Type, int Year);

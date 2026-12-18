namespace IskolarTunes.ViewModels;

public class SettingsViewModel
{
    public Dictionary<string, string> Values { get; set; } = new();
    public ProfileEditViewModel? Profile { get; set; }
    public SecurityInfo? Security { get; set; }
    public IReadOnlyList<Services.SongChoice> ReportableTracks { get; set; } = [];
}
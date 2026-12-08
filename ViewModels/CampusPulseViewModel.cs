using IskolarTunes.Services;

namespace IskolarTunes.ViewModels;

public sealed class CampusPulseViewModel
{
    public DateOnly Day { get; init; }
    public string? MyVibe { get; init; }
    public IReadOnlyList<PulseShare> Shares { get; init; } = Array.Empty<PulseShare>();
    public IReadOnlyList<Track> Tracks { get; init; } = Array.Empty<Track>();
    public bool IsCommunityMix { get; init; }
}

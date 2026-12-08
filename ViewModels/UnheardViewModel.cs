namespace IskolarTunes.ViewModels;

public sealed class UnheardViewModel
{
    public int? TrackId { get; init; }
    public int? NextTrackId { get; init; }
    public int Position { get; init; }
    public int Count { get; init; }
    public string? Genre { get; init; }
    public string? College { get; init; }
    public IReadOnlyList<string> Genres { get; init; } = Array.Empty<string>();
    public HomeTrackViewModel? Revealed { get; init; }
}

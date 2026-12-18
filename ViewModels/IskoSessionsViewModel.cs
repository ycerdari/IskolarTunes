namespace IskolarTunes.ViewModels;

public sealed class IskoSessionsViewModel
{
    public DateOnly Today { get; init; }
    public bool IsArtist { get; init; }
    public bool IsAdmin { get; init; }
    public string? EventType { get; init; }
    public IReadOnlyList<IskoSession> Events { get; init; } = [];
    public IReadOnlyList<IskoSession> ManagedEvents { get; init; } = [];
    public IReadOnlyList<SessionAudition> Mine { get; init; } = [];
    public IReadOnlyList<SessionAudition> Review { get; init; } = [];
    public IReadOnlyList<Services.SongChoice> MyTracks { get; init; } = [];
    public IReadOnlyDictionary<int, Track> AuditionTracks { get; init; } = new Dictionary<int, Track>();
}

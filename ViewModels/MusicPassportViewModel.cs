using IskolarTunes.Services;

namespace IskolarTunes.ViewModels;

public sealed record PassportSuggestion(int Id, string Title, string ArtistName, string College,
    string? Genre, int DurationSeconds, bool HasCover);

public sealed record PassportStop(PassportStamp Stamp, PassportSuggestion? Suggestion);

public sealed record MusicPassportViewModel(IReadOnlyList<PassportStop> Stops, int DistinctArtists,
    bool PrivateSession)
{
    public int EarnedCount => Stops.Count(s => s.Stamp.Earned);
    public int TotalTracks => Stops.Sum(s => s.Stamp.TrackCount);
    public int Progress => Stops.Count == 0 ? 0 : 100 * EarnedCount / Stops.Count;
}

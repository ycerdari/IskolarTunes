namespace IskolarTunes.ViewModels;

public sealed record ListeningEntry(int Id, DateTime PlayedAt, SearchTrackResultViewModel Song);

public sealed record ListeningHistoryViewModel(
    List<ListeningEntry> Entries, string Query, int Days, int Page, int Count,
    int DistinctTracks, int DistinctArtists, DateTime RemovableBefore);

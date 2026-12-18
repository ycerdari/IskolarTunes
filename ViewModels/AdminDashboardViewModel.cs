namespace IskolarTunes.ViewModels;

public sealed class AdminDashboardViewModel
{
    public DateTime CheckedUtc { get; init; }
    public int PendingMediaRemovals { get; init; }
    public int HeldTracks { get; init; }
    public int SubmittedArtists { get; init; }
    public IReadOnlyList<AdminActivityDay> Week { get; init; } = [];
    public IReadOnlyList<AdminRecentAction> Recent { get; init; } = [];
    public int Accounts { get; init; }
    public int ActiveAccounts { get; init; }
    public int PendingArtists { get; init; }
    public int OpenTrackReports { get; init; }
    public int OpenDedicationReports { get; init; }
    public int Tracks { get; init; }
    public int Releases { get; init; }
    public int Playlists { get; init; }
    public int Folders { get; init; }
    public int Dedications { get; init; }

    public int OpenReports => OpenTrackReports + OpenDedicationReports;
    public int ContentItems => Tracks + Releases + Playlists + Folders + Dedications;
}

public sealed record AdminActivityDay(DateTime Date, int Signups, int Actions);
public sealed record AdminRecentAction(DateTime When, string Action, string TargetType, string TargetId);
public sealed record AdminPager(string Label, string Key, int Number, bool HasMore, string Fragment = "")
{
    public static IReadOnlyList<string> Filters { get; } =
    [
        "search", "status", "role", "pageNumber", "includeDeleted", "trackId", "trackPage", "notePage",
        "queue", "sourceSearch", "destinationSearch", "sourcePage", "destinationPage"
    ];
}

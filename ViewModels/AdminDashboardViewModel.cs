namespace IskolarTunes.ViewModels;

public sealed class AdminDashboardViewModel
{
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

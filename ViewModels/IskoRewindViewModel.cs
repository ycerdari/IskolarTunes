using IskolarTunes.Services;

namespace IskolarTunes.ViewModels;

public sealed record IskoRewindViewModel(RewindPeriod Period, RewindSummary Summary,
    IReadOnlyList<RewindChapter> Chapters, bool PrivateSession, string Today,
    string From, string To, string? Error);

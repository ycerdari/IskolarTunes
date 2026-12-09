using IskolarTunes.Services;

namespace IskolarTunes.ViewModels;

public sealed record SemesterSoundtrackViewModel(SemesterActivity Activity, int Minutes, string? College,
    bool AllowFallback, bool Generated, SemesterMix Mix, string? Error);

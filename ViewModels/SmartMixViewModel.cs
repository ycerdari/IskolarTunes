using IskolarTunes.Services;

namespace IskolarTunes.ViewModels;

public sealed record SmartMixViewModel(SmartMix Rule, IReadOnlyList<SmartMix> Saved,
    IReadOnlyList<MixPick> Tracks, bool Neutral);

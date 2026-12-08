using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.ViewModels;

public sealed class CapsuleComposeViewModel
{
    [Required, StringLength(80)] public string Label { get; set; } = string.Empty;
    [Required, StringLength(500)] public string Message { get; set; } = string.Empty;
    [Range(1, int.MaxValue, ErrorMessage = "Choose a song.")] public int TrackId { get; set; }
    [Required, DataType(DataType.Date)] public DateOnly? UnlockOnManila { get; set; }
}

public sealed record CapsuleTrackOption(int Id, string Title, string ArtistName);
public sealed record CapsuleSummary(int Id, string Label, DateOnly UnlockOnManila, bool IsUnlocked);
public sealed record CapsuleListViewModel(DateOnly Today, IReadOnlyList<CapsuleSummary> Capsules);
public sealed record CapsuleComposePage(CapsuleComposeViewModel Input, DateOnly Today,
    IReadOnlyList<CapsuleTrackOption> Tracks, string Search);
public sealed record CapsulePlayableTrack(int Id, string Title, string ArtistName, string College,
    int DurationSeconds, string? Genre, bool HasCover);
public sealed record CapsuleOpenViewModel(string Label, DateOnly UnlockOnManila, string Message,
    CapsulePlayableTrack? Track);

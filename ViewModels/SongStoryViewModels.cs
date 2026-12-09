using System.ComponentModel.DataAnnotations;
using IskolarTunes.Models;

namespace IskolarTunes.ViewModels;

public sealed class SongStoryInput
{
    [Range(0, int.MaxValue)]
    public int StartSeconds { get; set; }
    [Required, StringLength(80)]
    public string Title { get; set; } = string.Empty;
    [Required, StringLength(500)]
    public string Body { get; set; } = string.Empty;
}

public sealed record SongStoryTrackViewModel(Track Track, IReadOnlyList<SongStoryChapter> Chapters);

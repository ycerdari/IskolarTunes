using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public enum SongStoryStatus { Pending, Approved, Rejected }

public class SongStoryChapter
{
    public int Id { get; set; }
    public int TrackId { get; set; }
    public Track Track { get; set; } = null!;
    public int StartSeconds { get; set; }
    [Required, StringLength(80)]
    public string Title { get; set; } = string.Empty;
    [Required, StringLength(500)]
    public string Body { get; set; } = string.Empty;
    public SongStoryStatus Status { get; set; }
    [Timestamp]
    public byte[] Version { get; set; } = null!;
}

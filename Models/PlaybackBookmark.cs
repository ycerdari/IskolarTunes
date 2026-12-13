using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public sealed class PlaybackBookmark
{
    [Key] public string UserId { get; set; } = "";
    [ConcurrencyCheck] public Guid Revision { get; set; }
    [MaxLength(800)] public string Queue { get; set; } = "";
    public int TrackId { get; set; }
    public double Seconds { get; set; }
    public DateTime UpdatedAt { get; set; }
}

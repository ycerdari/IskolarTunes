using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public sealed class TrackLyrics
{
    [Key] public int TrackId { get; set; }
    [ConcurrencyCheck] public Guid Revision { get; set; }
    public int? InstrumentalId { get; set; }
    public string? InstrumentalVersion { get; set; }
    public bool AllowOffline { get; set; }
    public string AudioVersion { get; set; } = "";
    [MaxLength(32000)] public string Text { get; set; } = "";
}

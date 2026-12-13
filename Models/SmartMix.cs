using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public sealed class SmartMix
{
    public int Id { get; set; }
    public string OwnerId { get; set; } = "";
    [MaxLength(40)] public string? Name { get; set; }
    [MaxLength(100)] public string? Genre { get; set; }
    [MaxLength(100)] public string? Artist { get; set; }
    [MaxLength(10)] public string? College { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? Until { get; set; }
    public bool Unplayed { get; set; }
    [ConcurrencyCheck] public Guid Revision { get; set; }
}

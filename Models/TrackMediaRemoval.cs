using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

// Only permanent deletion creates a work item. The artist can retry failed I/O.
public sealed class TrackMediaRemoval
{
    public int Id { get; set; }
    [MaxLength(450)] public required string OwnerId { get; init; }
    public required string AudioName { get; init; }
    public string? CoverName { get; init; }
}

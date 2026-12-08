using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public sealed class DedicationCapsule
{
    public int Id { get; set; }
    [Required, MaxLength(450)] public string OwnerId { get; set; } = string.Empty;
    public ApplicationUser Owner { get; set; } = null!;
    [Required, StringLength(80)] public string Label { get; set; } = string.Empty;
    [Required, StringLength(500)] public string Message { get; set; } = string.Empty;
    // A logical reference: a removed song must not block track deletion or erase the letter.
    public int TrackId { get; set; }
    public DateOnly UnlockOnManila { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

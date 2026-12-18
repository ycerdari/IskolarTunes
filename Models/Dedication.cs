using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public class Dedication
{
    public int Id { get; set; }

    public string? RecipientUserId { get; set; }
    public string? FromUserId { get; set; }
    public ApplicationUser? FromUser { get; set; }

    [Required, StringLength(40)]
    public string FromName { get; set; } = string.Empty;

    public bool IsAnonymous { get; set; }

    [Required, StringLength(40)]
    public string ToName { get; set; } = string.Empty;

    public int? TrackId { get; set; }
    public Track? Track { get; set; }

    [Required, StringLength(140)]
    public string Message { get; set; } = string.Empty;

    // Owner-customized stationery; constrained values are enforced by DedicationService.
    [StringLength(24)]
    public string PaperTemplate { get; set; } = "notebook";

    [StringLength(24)]
    public string PaperColor { get; set; } = "cream";

    [StringLength(24)]
    public string Handwriting { get; set; } = "diary";

    [StringLength(24)]
    public string Sticker { get; set; } = "heart";

    [StringLength(12)]
    public string Privacy { get; set; } = "Public";

    // Unguessable token required for link-only access by another user.
    [StringLength(32)]
    public string? ShareToken { get; set; }

    public bool IsArchived { get; set; }
    public DateTime? OwnerDeletedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public bool IsHidden { get; set; }
    public DateTime? AdminDeletedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

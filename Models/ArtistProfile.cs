using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public class ArtistProfile
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    [Required, StringLength(60)]
    public string StageName { get; set; } = string.Empty;

    [StringLength(255)]
    public string? ProfilePhotoPath { get; set; }

    [StringLength(100)]
    public string? College { get; set; }

    [StringLength(500)]
    public string? Bio { get; set; }

    // A bounded, validated list of artist links, independent of listener social links.
    public string? LinksJson { get; set; }

    // Resolve against the owner's currently visible releases before displaying.
    public int? PickReleaseId { get; set; }

    public ArtistStatus Status { get; set; } = ArtistStatus.Pending;

    // Private review material. Legacy profiles have no submission until their owner applies.
    [System.Text.Json.Serialization.JsonIgnore, StringLength(1000)]
    public string? SampleUrl { get; set; }

    [System.Text.Json.Serialization.JsonIgnore, StringLength(500)]
    public string? Contribution { get; set; }

    [System.Text.Json.Serialization.JsonIgnore, ConcurrencyCheck]
    public Guid? SubmissionId { get; set; }

    public DateTime? SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }

    [System.Text.Json.Serialization.JsonIgnore, StringLength(450)]
    public string? ReviewedById { get; set; }

    [System.Text.Json.Serialization.JsonIgnore, StringLength(300)]
    public string? ReviewNote { get; set; }

    public bool IsVerified { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

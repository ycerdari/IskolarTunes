using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public class ApplicationUser : IdentityUser
{
    public Guid DedicationCode { get; set; } = Guid.NewGuid();
    public string FullName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AdminSuspendedAt { get; set; }
    public DateTime? AdminArchivedAt { get; set; }

    [StringLength(100)]
    public string? College { get; set; }

    [StringLength(80)]
    public string? Program { get; set; }

    public DateOnly? Birthdate { get; set; }

    [StringLength(500)]
    public string? Bio { get; set; }

    [StringLength(80)]
    public string? Location { get; set; }

    [StringLength(200)]
    public string? Website { get; set; }

    [StringLength(30)]
    public string? Pronouns { get; set; }

    // Which fields other signed-in users may see. Default keeps your artist page working
    // exactly as today (name and college public); everything new starts private.
    public ProfileField PublicFields { get; set; } = ProfileField.FullName | ProfileField.College;

    public ICollection<UserSocialLink> SocialLinks { get; set; } = new List<UserSocialLink>();
    public ArtistProfile? ArtistProfile { get; set; }
}
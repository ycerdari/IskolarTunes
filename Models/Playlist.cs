using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public class Playlist
{
    public const int MaxNameLength = 100;
    public int Id { get; set; }

    [Required, StringLength(MaxNameLength)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    public bool IsPublic { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AdminDeletedAt { get; set; }

    [Required]
    public string OwnerId { get; set; } = string.Empty;
    public ApplicationUser? Owner { get; set; }

    public ICollection<PlaylistTrack> PlaylistTracks { get; set; } = new List<PlaylistTrack>();
}
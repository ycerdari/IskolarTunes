using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public sealed class PlaylistGuest
{
    public int Id { get; set; }
    public int PlaylistId { get; set; }
    public Playlist Playlist { get; set; } = null!;
    public string? UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public bool CanEdit { get; set; }
    [StringLength(64), ConcurrencyCheck] public string? InviteHash { get; set; }
    public DateTime ExpiresAt { get; set; }
}

namespace IskolarTunes.Models;

public sealed class Follow
{
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
    public int ArtistProfileId { get; set; }
    public ArtistProfile ArtistProfile { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

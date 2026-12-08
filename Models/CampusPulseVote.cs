namespace IskolarTunes.Models;

// Only the latest voluntary music-vibe selection is retained per account.
public sealed class CampusPulseVote
{
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    public DateOnly ManilaDay { get; set; }
    public string VibeCode { get; set; } = string.Empty;
}

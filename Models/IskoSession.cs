using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public enum SessionAuditionStatus { Pending, Accepted, Declined, Withdrawn }

public sealed class IskoSession
{
    public int Id { get; set; }
    [Required, StringLength(100)] public string Title { get; set; } = "";
    [Required, StringLength(40)] public string EventType { get; set; } = "";
    public DateOnly EventDay { get; set; }
    public DateOnly ApplyUntil { get; set; }
    public bool Closed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Timestamp] public byte[] Version { get; set; } = null!;
}

public sealed class SessionAudition
{
    public int SessionId { get; set; }
    public IskoSession Session { get; set; } = null!;
    [Required] public string ArtistId { get; set; } = "";
    public ApplicationUser Artist { get; set; } = null!;
    // Soft reference: deleting a track must not block track/account deletion.
    // Always revalidate ownership and public eligibility before exposing the track.
    public int TrackId { get; set; }
    public SessionAuditionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Timestamp] public byte[] Version { get; set; } = null!;
}

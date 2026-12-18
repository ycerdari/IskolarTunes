using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public enum NotificationType { Release, Dedication, Follow, Gig, System, ArtistReview, TrackModeration }
public enum NotificationTargetType { None, Track, Artist, Dedication }

public sealed class Notification
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
    public NotificationType Type { get; set; }
    [MaxLength(150)] public string ActorName { get; set; } = string.Empty;
    [MaxLength(300)] public string Text { get; set; } = string.Empty;
    public NotificationTargetType TargetType { get; set; }
    [MaxLength(450)] public string? TargetId { get; set; }
    public bool IsRead { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

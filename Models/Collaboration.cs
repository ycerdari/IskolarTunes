using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public enum CollaborationStatus { Pending, Open, Closed, Rejected }
public enum CollaborationApplicationStatus { Pending, Accepted, Declined, Withdrawn }

public sealed class CollaborationRequest
{
    public int Id { get; set; }
    [Required, StringLength(450)] public string OwnerId { get; set; } = string.Empty;
    public ApplicationUser Owner { get; set; } = null!;
    [Required, StringLength(40)] public string Role { get; set; } = string.Empty;
    [Required, StringLength(40)] public string Genre { get; set; } = string.Empty;
    [Required, StringLength(40)] public string ProjectType { get; set; } = string.Empty;
    public CollaborationStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Timestamp] public byte[] Version { get; set; } = null!;
    public ICollection<CollaborationApplication> Applications { get; set; } = new List<CollaborationApplication>();
}

public sealed class CollaborationApplication
{
    public int RequestId { get; set; }
    public CollaborationRequest Request { get; set; } = null!;
    [Required, StringLength(450)] public string ApplicantId { get; set; } = string.Empty;
    public ApplicationUser Applicant { get; set; } = null!;
    public CollaborationApplicationStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Timestamp] public byte[] Version { get; set; } = null!;
}

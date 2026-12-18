using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public class TakedownReport
{
    public int Id { get; set; }

    public string? ReporterUserId { get; set; }
    public ApplicationUser? Reporter { get; set; }

    public int? TrackId { get; set; }
    public Track? Track { get; set; }

    [Required, StringLength(300)]
    public string Reason { get; set; } = string.Empty;

    public ModerationReportStatus Status { get; set; } = ModerationReportStatus.Open;
    public DateTime? ResolvedAt { get; set; }
    [MaxLength(450)] public string? ResolvedById { get; set; }
    [MaxLength(120)] public string? DecisionNote { get; set; }
    public DateTime? RestoredAt { get; set; }
    [MaxLength(450)] public string? RestoredById { get; set; }
    [MaxLength(120)] public string? RestorationNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

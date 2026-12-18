using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Models;

// Keep historical identifiers even after the associated accounts or content are removed.
[Index(nameof(OccurredUtc), nameof(Id))]
[Index(nameof(ActorId))]
[Index(nameof(Action))]
public sealed class AdminAuditEntry
{
    public long Id { get; private set; }
    public DateTime OccurredUtc { get; private set; } = DateTime.UtcNow;
    [MaxLength(450)] public required string ActorId { get; init; }
    [MaxLength(64)] public required string Action { get; init; }
    [MaxLength(40)] public required string TargetType { get; init; }
    [MaxLength(450)] public required string TargetId { get; init; }
    [MaxLength(450)] public string? RelatedId { get; init; }
    [MaxLength(300)] public string? Reason { get; init; }
}

using IskolarTunes.Data;

namespace IskolarTunes.Services;

public static class AdminAudit
{
    // Stage only. The caller commits this entry together with the business change.
    public static void RecordAdmin(this ApplicationDbContext db, string actor, string action,
        string targetType, object targetId, string? reason = null, string? relatedId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        if (reason?.Trim().Length > 300) throw new ArgumentOutOfRangeException(nameof(reason));
        db.AdminAuditEntries.Add(new AdminAuditEntry
        {
            ActorId = actor, Action = action, TargetType = targetType, TargetId = targetId.ToString()!,
            RelatedId = relatedId, Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        });
    }
}

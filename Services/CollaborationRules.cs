namespace IskolarTunes.Services;

public static class CollaborationRules
{
    public static IReadOnlyList<string> Roles { get; } = Array.AsReadOnly(new[] { "Vocalist", "Songwriter", "Instrumentalist", "Producer", "Audio editor", "Cover artist" });
    public static IReadOnlyList<string> Genres { get; } = Array.AsReadOnly(new[] { "Acoustic", "Alternative", "Classical", "Electronic", "Folk", "Hip-hop", "Indie", "Jazz", "OPM", "Pop", "R&B", "Rock", "Other" });
    public static IReadOnlyList<string> ProjectTypes { get; } = Array.AsReadOnly(new[] { "Original single", "EP", "Instrumental", "Campus soundtrack" });
    public static bool IsValid(string? role, string? genre, string? projectType) =>
        role != null && genre != null && projectType != null && Roles.Contains(role) && Genres.Contains(genre) && ProjectTypes.Contains(projectType);
    public static bool CanApply(CollaborationRequest request, string userId) => request.Status == CollaborationStatus.Open && request.OwnerId != userId;
    public static bool CanDecide(CollaborationRequest request, CollaborationApplication application, string userId) =>
        request.OwnerId == userId && request.Status == CollaborationStatus.Open && application.Status == CollaborationApplicationStatus.Pending;
    public static bool CanWithdraw(CollaborationApplication application, string userId) => application.ApplicantId == userId &&
        application.Status is CollaborationApplicationStatus.Pending or CollaborationApplicationStatus.Accepted;
}

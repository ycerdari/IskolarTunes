namespace IskolarTunes.Services;

public static class IskoSessionRules
{
    public static IReadOnlyList<string> EventTypes { get; } = Array.AsReadOnly(new[]
    { "Foundation week", "University concert", "Organization showcase", "Cultural program", "Campus festival" });
    public static DateOnly Today(DateTime utc) => DateOnly.FromDateTime(TimeHelper.ToManila(utc));
    public static bool ValidDates(DateOnly today, DateOnly deadline, DateOnly day) =>
        deadline >= today && day > today && deadline < day && day.DayNumber - today.DayNumber <= 366;
    public static bool CanApply(IskoSession session, DateOnly today) =>
        !session.Closed && today <= session.ApplyUntil && today < session.EventDay;
    public static bool CanReview(IskoSession session, SessionAudition audition, DateOnly today) =>
        !session.Closed && today <= session.EventDay && audition.Status == SessionAuditionStatus.Pending;
    public static bool CanWithdraw(SessionAudition audition) =>
        audition.Status is SessionAuditionStatus.Pending or SessionAuditionStatus.Accepted;
}

using IskolarTunes.Models;
using IskolarTunes.Services;

namespace IskolarTunes.Tests;

public class IskoSessionRulesTests
{
    private static readonly DateOnly Day = new(2026, 12, 8);
    [Fact] public void ManilaDateChangesAtUtc1600() => Assert.Equal(Day.AddDays(1), IskoSessionRules.Today(new DateTime(2026, 12, 8, 16, 0, 0, DateTimeKind.Utc)));
    [Fact] public void DeadlineMayBeToday() => Assert.True(IskoSessionRules.ValidDates(Day, Day, Day.AddDays(1)));
    [Fact] public void DeadlineMustPrecedeEvent() => Assert.False(IskoSessionRules.ValidDates(Day, Day.AddDays(1), Day.AddDays(1)));
    [Fact] public void PastAndExcessiveDatesRejected() { Assert.False(IskoSessionRules.ValidDates(Day, Day.AddDays(-1), Day.AddDays(1))); Assert.False(IskoSessionRules.ValidDates(Day, Day, Day.AddDays(367))); }
    [Fact] public void ApplicationDeadlineIsInclusive() { var s = new IskoSession { ApplyUntil = Day, EventDay = Day.AddDays(2) }; Assert.True(IskoSessionRules.CanApply(s, Day)); Assert.False(IskoSessionRules.CanApply(s, Day.AddDays(1))); }
    [Fact] public void ClosedSessionRejectsApplicationsAndReview() { var s = new IskoSession { Closed = true, ApplyUntil = Day, EventDay = Day.AddDays(2) }; Assert.False(IskoSessionRules.CanApply(s, Day)); Assert.False(IskoSessionRules.CanReview(s, new SessionAudition(), Day)); }
    [Fact] public void ReviewOnlyPendingBeforeOrOnEvent() { var s = new IskoSession { EventDay = Day }; var a = new SessionAudition(); Assert.True(IskoSessionRules.CanReview(s, a, Day)); Assert.False(IskoSessionRules.CanReview(s, a, Day.AddDays(1))); a.Status = SessionAuditionStatus.Accepted; Assert.False(IskoSessionRules.CanReview(s, a, Day)); }
    [Fact] public void WithdrawalOnlyPendingOrAccepted() { var a = new SessionAudition(); Assert.True(IskoSessionRules.CanWithdraw(a)); a.Status = SessionAuditionStatus.Accepted; Assert.True(IskoSessionRules.CanWithdraw(a)); a.Status = SessionAuditionStatus.Declined; Assert.False(IskoSessionRules.CanWithdraw(a)); }
}

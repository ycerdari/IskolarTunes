using IskolarTunes.Services;

namespace IskolarTunes.Tests;

public class CapsuleRulesTests
{
    [Fact]
    public void UnlockChangesAtManilaMidnight()
    {
        var unlockOn = new DateOnly(2026, 12, 9);
        var before = new DateTimeOffset(2026, 12, 8, 15, 59, 59, TimeSpan.Zero);
        var after = before.AddSeconds(1);
        Assert.False(CapsuleRules.IsUnlocked(unlockOn, CapsuleRules.ManilaDay(before)));
        Assert.True(CapsuleRules.IsUnlocked(unlockOn, CapsuleRules.ManilaDay(after)));
    }

    [Fact]
    public void SealingRequiresFutureDateWithinTenYears()
    {
        var today = new DateOnly(2026, 12, 8);
        Assert.False(CapsuleRules.CanSeal(today.AddDays(-1), today));
        Assert.False(CapsuleRules.CanSeal(today, today));
        Assert.True(CapsuleRules.CanSeal(today.AddDays(1), today));
        Assert.True(CapsuleRules.CanSeal(today.AddYears(10), today));
        Assert.False(CapsuleRules.CanSeal(today.AddYears(10).AddDays(1), today));
    }
}

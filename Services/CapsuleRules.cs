namespace IskolarTunes.Services;

public static class CapsuleRules
{
    // Manila uses UTC+08:00 without daylight saving time.
    public static DateOnly ManilaDay(DateTimeOffset instant) =>
        DateOnly.FromDateTime(instant.ToOffset(TimeSpan.FromHours(8)).DateTime);

    public static bool CanSeal(DateOnly unlockOn, DateOnly today) =>
        unlockOn > today && unlockOn <= today.AddYears(10);

    public static bool IsUnlocked(DateOnly unlockOn, DateOnly today) => unlockOn <= today;
}

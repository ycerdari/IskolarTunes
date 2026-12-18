using IskolarTunes.Services;

namespace IskolarTunes.NUnit.Tests;

[TestFixture]
public sealed class MusicalTimeCapsuleTests
{
    [TestCase(-1, false)]
    [TestCase(0, true)]
    [TestCase(1, true)]
    public void NewYearCapsule_OpensAtManilaMidnight(int secondsFromMidnight, bool expected)
    {
        // Arrange
        var unlockDate = new DateOnly(2027, 1, 1);
        var instant = new DateTimeOffset(2026, 12, 31, 16, 0, 0, TimeSpan.Zero)
            .AddSeconds(secondsFromMidnight);

        // Act
        var unlocked = CapsuleRules.IsUnlocked(unlockDate, CapsuleRules.ManilaDay(instant));

        // Assert
        Assert.That(unlocked, Is.EqualTo(expected));
    }

    [TestCase(2028, 2, 29, false)]
    [TestCase(2028, 3, 1, true)]
    [TestCase(2038, 2, 28, true)]
    [TestCase(2038, 3, 1, false)]
    public void LeapDaySeal_RequiresFutureDateWithinTenYears(int year, int month, int day, bool expected)
    {
        // Arrange
        var today = new DateOnly(2028, 2, 29);
        var unlockDate = new DateOnly(year, month, day);

        // Act
        var allowed = CapsuleRules.CanSeal(unlockDate, today);

        // Assert
        Assert.That(allowed, Is.EqualTo(expected));
    }
}

using IskolarTunes.Services;

namespace IskolarTunes.Tests;

public class SongStoryRulesTests
{
    [Theory]
    [InlineData(0, 60, true)]
    [InlineData(59, 60, true)]
    [InlineData(60, 60, false)]
    [InlineData(-1, 60, false)]
    [InlineData(0, 0, false)]
    [InlineData(61, 60, false)]
    public void TimestampMustFitTrack(int seconds, int duration, bool valid) =>
        Assert.Equal(valid, SongStoryRules.ValidTimestamp(seconds, duration));

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(75, "1:15")]
    [InlineData(3601, "60:01")]
    public void FormatsTrackTime(int seconds, string expected) =>
        Assert.Equal(expected, SongStoryRules.FormatTimestamp(seconds));
}

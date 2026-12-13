using IskolarTunes.Services;

namespace IskolarTunes.Tests;

public class LyricSheetTests
{
    [Fact]
    public void ParseSupportsPlainAndMillisecondLyrics()
    {
        Assert.Null(Assert.Single(LyricSheet.Parse("Hello", 2)).Milliseconds);
        var cues = LyricSheet.Parse("[00:00.1] Start\r\n[01:00.023] End", 61);
        Assert.Equal(100, cues[0].Milliseconds);
        Assert.Equal(60023, cues[1].Milliseconds);
    }

    [Theory]
    [InlineData("[00:04] a\n[00:04] b")]
    [InlineData("[00:07] a\n[00:03] b")]
    [InlineData("[00:10] a")]
    [InlineData("[00:62] a")]
    [InlineData("Verse\n[00:01] b")]
    [InlineData("\0")]
    public void InvalidSheetsAreRejected(string text) =>
        Assert.Throws<FormatException>(() => LyricSheet.Parse(text, 10));

    [Fact]
    public void CustomEqBoundsAreEnforced()
    {
        var low = SettingsCatalog.Find("eqLow")!;
        Assert.True(SettingsCatalog.IsValid(low, "-9"));
        Assert.False(SettingsCatalog.IsValid(low, "13"));
    }
}

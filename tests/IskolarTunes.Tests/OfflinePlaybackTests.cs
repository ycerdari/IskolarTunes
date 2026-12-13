using IskolarTunes.Services;

namespace IskolarTunes.Tests;

public sealed class OfflinePlaybackTests
{
    [Fact]
    public void NewSheetsDoNotGrantOfflineRights() => Assert.False(new Models.TrackLyrics().AllowOffline);

    [Fact]
    public void VariantsAreDistinctForReplacementAudio()
    {
        Assert.NotEqual(AudioVariants.Name("a.wav"), AudioVariants.Name("b.wav"));
        Assert.Equal("a.wav.96.mp3", AudioVariants.Name("audio/a.wav"));
    }
}

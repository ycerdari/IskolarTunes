using IskolarTunes.Services;

namespace IskolarTunes.NUnit.Tests;

[TestFixture]
public sealed class CampusPulseTests
{
    [Test]
    public void InvalidAndEmptyTallies_CannotPushNineVotesOverTheThreshold()
    {
        // Arrange
        PulseTally[] votes = [new("chill", 9), new("unknown", 40), new("focus", 0)];

        // Act
        var shares = CampusPulse.Publish(votes);

        // Assert
        Assert.That(shares, Is.Empty);
    }

    [Test]
    public void SplitTallies_AtBothMinimums_PublishTwoEqualShares()
    {
        // Arrange
        PulseTally[] votes = [new("chill", 3), new("focus", 5), new("chill", 2)];

        // Act
        var shares = CampusPulse.Publish(votes);

        // Assert
        Assert.That(shares.Select(s => (s.Vibe.Code, s.ApproximatePercent)),
            Is.EquivalentTo(new[] { ("chill", 50), ("focus", 50) }));
    }

    [Test]
    public void SmallGroup_DoesNotReducePublishedShares()
    {
        // Arrange
        PulseTally[] votes = [new("focus", 12), new("energy", 8), new("chill", 4)];

        // Act
        var shares = CampusPulse.Publish(votes);

        // Assert
        Assert.That(shares.Select(s => (s.Vibe.Code, s.ApproximatePercent)),
            Is.EqualTo(new[] { ("focus", 60), ("energy", 40) }));
    }

    [Test]
    public void TiedLeaders_IncludeSharedGenreOnceAndExcludeLosingGenres()
    {
        // Arrange
        PulseShare[] shares =
        [
            new(CampusPulse.Find("focus")!, 40),
            new(CampusPulse.Find("chill")!, 40),
            new(CampusPulse.Find("energy")!, 20)
        ];

        // Act
        var genres = CampusPulse.MixGenres(shares);

        // Assert
        using (Assert.EnterMultipleScope())
        {
            Assert.That(genres, Does.Contain("Instrumental"));
            Assert.That(genres, Does.Contain("Acoustic"));
            Assert.That(genres.Count(g => g == "Lo-fi"), Is.EqualTo(1));
            Assert.That(genres, Does.Not.Contain("Dance"));
        }
    }
}

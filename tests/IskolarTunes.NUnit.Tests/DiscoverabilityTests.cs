using IskolarTunes.Data;
using IskolarTunes.Models;

namespace IskolarTunes.NUnit.Tests;

[TestFixture]
public sealed class DiscoverabilityTests
{
    private static Track Song(int id, TrackVisibility visibility = TrackVisibility.Public) => new()
    {
        Id = id,
        UploaderId = "artist",
        Uploader = new ApplicationUser
        {
            Id = "artist",
            ArtistProfile = new ArtistProfile { Status = ArtistStatus.Approved }
        },
        Visibility = visibility
    };

    [TestCase(TrackVisibility.Public, true, true)]
    [TestCase(TrackVisibility.Unlisted, false, true)]
    [TestCase(TrackVisibility.Draft, false, false)]
    public void ListenerAccess_RespectsVisibility(TrackVisibility visibility, bool listed, bool viewable)
    {
        // Arrange
        var songs = new[] { Song(1, visibility) }.AsQueryable();

        // Act
        var inCatalogue = songs.PublicTracks().Any();
        var byDirectLink = songs.ViewableTracks(viewerId: "listener").Any();

        // Assert
        Assert.That((inCatalogue, byDirectLink), Is.EqualTo((listed, viewable)));
    }

    [TestCase(TrackVisibility.Public)]
    [TestCase(TrackVisibility.Unlisted)]
    public void ActiveTakedown_BlocksDiscoveryAndDirectAccessEvenForUploader(TrackVisibility visibility)
    {
        // Arrange
        var removed = Song(2, visibility);
        removed.ActiveTakedownReportId = 17;
        var songs = new[] { Song(1), removed }.AsQueryable();

        // Act
        var catalogue = songs.PublicTracks().Select(t => t.Id).ToArray();
        var listener = songs.ViewableTracks(viewerId: "listener").Select(t => t.Id).ToArray();
        var uploader = songs.ViewableTracks(viewerId: "artist").Select(t => t.Id).ToArray();

        // Assert
        using (Assert.EnterMultipleScope())
        {
            Assert.That(catalogue, Is.EqualTo(new[] { 1 }));
            Assert.That(listener, Is.EqualTo(new[] { 1 }));
            Assert.That(uploader, Is.EqualTo(new[] { 1 }));
        }
    }

    [Test]
    public void ArchivedRelease_HidesOnlyItsOwnTracksFromTheCatalogue()
    {
        // Arrange
        var archived = Song(2);
        archived.ReleaseId = 7;
        archived.Release = new Release { Id = 7, AdminDeletedAt = DateTime.UnixEpoch };
        var active = Song(3);
        active.ReleaseId = 8;
        active.Release = new Release { Id = 8 };
        var songs = new[] { Song(1), archived, active }.AsQueryable();

        // Act
        var ids = songs.PublicTracks().Select(t => t.Id).ToArray();

        // Assert
        Assert.That(ids, Is.EquivalentTo(new[] { 1, 3 }));
    }
}

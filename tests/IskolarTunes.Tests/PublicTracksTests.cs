using IskolarTunes.Data;
using IskolarTunes.Models;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class PublicTracksTests
{
    [Fact]
    public async Task ArchivingAndRestoringAReleaseChangesWhichPublicTracksAreListed()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options);
        var artist = new ApplicationUser { Id = "artist", FullName = "Artist" };
        artist.ArtistProfile = new ArtistProfile { StageName = "Artist", Status = ArtistStatus.Approved };
        var release = new Release { Title = "Album", Owner = artist };
        db.Tracks.AddRange(
            new Track { Title = "Album track", Uploader = artist, Release = release, AudioFilePath = "album.wav" },
            new Track { Title = "Standalone", Uploader = artist, AudioFilePath = "standalone.wav" });
        await db.SaveChangesAsync();
        release.AdminDeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var titles = db.Tracks.PublicTracks().OrderBy(track => track.Title).Select(track => track.Title);
        Assert.Equal(new[] { "Standalone" }, await titles.ToArrayAsync());

        var archived = await db.Releases.IgnoreQueryFilters().SingleAsync();
        archived.AdminDeletedAt = null;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(new[] { "Album track", "Standalone" }, await titles.ToArrayAsync());
    }
}

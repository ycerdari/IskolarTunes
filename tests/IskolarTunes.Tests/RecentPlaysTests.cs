using IskolarTunes.Data;
using IskolarTunes.Models;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class RecentPlaysTests
{
    [Fact]
    public async Task RecentPlaysAreNewestFirstOnePerTrackAndHideExplicitWhenOff()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var artist = new ApplicationUser { Id = "artist", FullName = "Artist" };
        artist.ArtistProfile = new ArtistProfile { StageName = "Artist", Status = ArtistStatus.Approved };
        var listener = new ApplicationUser { Id = "listener", FullName = "Listener" };
        var clean = new Track { Title = "Clean", Uploader = artist, AudioFilePath = "a.wav" };
        var loud = new Track { Title = "Loud", Uploader = artist, AudioFilePath = "b.wav", IsExplicit = true };
        db.Users.Add(listener);
        db.Tracks.AddRange(clean, loud);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        db.TrackPlays.AddRange(
            new TrackPlay { TrackId = clean.Id, UserId = "listener", PlayedAt = now.AddMinutes(-30) },
            new TrackPlay { TrackId = loud.Id, UserId = "listener", PlayedAt = now.AddMinutes(-20) },
            new TrackPlay { TrackId = clean.Id, UserId = "listener", PlayedAt = now.AddMinutes(-10) });
        await db.SaveChangesAsync();

        // Newest play first, and a replayed song appears once.
        var all = await db.RecentPlaysForUser("listener").ToListAsync();
        Assert.Equal(new[] { clean.Id, loud.Id }, all.Select(r => r.TrackId).ToArray());

        // Explicit off: the explicit song disappears from history.
        var filtered = await db.RecentPlaysForUser("listener", allowExplicit: false).ToListAsync();
        Assert.Equal(new[] { clean.Id }, filtered.Select(r => r.TrackId).ToArray());
    }
}
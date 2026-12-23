using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class MusicPassportTests
{
    [Fact]
    public void EmptyPassportIncludesOnlySupportedColleges()
    {
        var stamps = MusicPassport.BuildStamps(Array.Empty<PassportDiscovery>());
        Assert.Equal(Colleges.Filters, stamps.Select(s => s.College).ToArray());
        Assert.All(stamps, s => Assert.False(s.Earned));
    }

    [Fact]
    public void ReplaysAndDuplicateArtistsDoNotInflateDiscoveryCounts()
    {
        var stamps = MusicPassport.BuildStamps(new[] {
            new PassportDiscovery("CCIS", 1, "a"), new PassportDiscovery("CCIS", 1, "a"),
            new PassportDiscovery("CCIS", 2, "a"), new PassportDiscovery("CAL", 3, "b"),
            new PassportDiscovery(Colleges.Other, 4, "c") });
        var ccis = Assert.Single(stamps, s => s.College == "CCIS");
        Assert.True(ccis.Earned);
        Assert.Equal(2, ccis.TrackCount);
        Assert.Equal(1, ccis.ArtistCount);
        Assert.Equal(2, stamps.Count(s => s.Earned));
        Assert.DoesNotContain(stamps, s => s.College == Colleges.Other);
    }

    [Fact]
    public async Task OnlyCurrentListenersEligiblePublicTracksCount()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options);
        var listener = new ApplicationUser { Id = "listener" };
        var other = new ApplicationUser { Id = "other" };
        var artist = new ApplicationUser { Id = "artist" };
        var pending = new ApplicationUser { Id = "pending" };
        foreach (var user in new[] { listener, artist, pending })
            user.ArtistProfile = new ArtistProfile { User = user, StageName = user.Id,
                Status = user == pending ? ArtistStatus.Pending : ArtistStatus.Approved };
        db.Users.AddRange(listener, other, artist, pending);
        Track Song(string title, ApplicationUser owner, string college = "CCIS", TrackVisibility visibility = TrackVisibility.Public)
        {
            var song = new Track { Title = title, Uploader = owner, College = college,
                Visibility = visibility, AudioFilePath = "sample.wav", FileFormat = "wav" };
            db.Tracks.Add(song);
            return song;
        }
        var eligible = Song("Public", artist);
        var draft = Song("Draft", artist, visibility: TrackVisibility.Draft);
        var unlisted = Song("Unlisted", artist, visibility: TrackVisibility.Unlisted);
        var own = Song("Own", listener);
        var unapproved = Song("Pending", pending);
        var unspecified = Song("Other college", artist, Colleges.Other);
        var notMine = Song("Other listener", artist);
        foreach (var song in new[] { eligible, eligible, draft, unlisted, own, unapproved, unspecified })
            db.TrackPlays.Add(new TrackPlay { Track = song, User = listener });
        db.TrackPlays.Add(new TrackPlay { Track = notMine, User = other });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var result = await MusicPassport.Discoveries(db, listener.Id, true).ToListAsync();
        Assert.Equal(eligible.Id, Assert.Single(result).TrackId);
        var suggestion = Assert.Single(await MusicPassport.Suggestions(db, listener.Id, true).ToListAsync());
        Assert.Equal(notMine.Id, suggestion.Id);
        foreach (var t in await db.Tracks.Where(t => t.UploaderId == artist.Id).ToListAsync())
            t.IsExplicit = true;
        await db.SaveChangesAsync();
        Assert.Empty(await MusicPassport.Discoveries(db, listener.Id, false).ToListAsync());
        Assert.Empty(await MusicPassport.Suggestions(db, listener.Id, false).ToListAsync());
    }
}

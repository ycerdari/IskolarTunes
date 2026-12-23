using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public sealed class SmartMixTests
{
    [Fact]
    public async Task MixFiltersAndPrivateSessionsRespectTrackAccess()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var artist = new ApplicationUser { Id = "singer", FullName = "Singer",
            ArtistProfile = new ArtistProfile { StageName = "A", Status = ArtistStatus.Approved } };
        for (int i = 0; i < 4; i++)
            db.Tracks.Add(new Track { Id = i + 1, Title = "Track", College = "CCIS", Uploader = artist,
                AudioFilePath = "sample", Genre = "Pop", IsExplicit = i == 2,
                Visibility = i == 3 ? TrackVisibility.Draft : TrackVisibility.Public });
        db.Users.Add(new ApplicationUser { Id = "me" });
        db.TrackPlays.Add(new TrackPlay { UserId = "me", TrackId = 1 });
        await db.SaveChangesAsync();
        var settings = new UserSettingsService(db);
        await settings.SetAsync("me", "expl", "0");
        var service = new SmartMixService(db, settings);
        var rule = new SmartMix { Genre = "Pop", Unplayed = true };
        Assert.Equal(2, Assert.Single(await service.Preview("me", rule, false, default)).Id);
        var neutral = await service.Preview("me", rule, true, default);
        Assert.Equal(2, neutral.Count);
        Assert.All(neutral, t => Assert.Equal(0, t.Score));
        rule.College = "CE";
        Assert.Empty(await service.Preview("me", rule, true, default));
    }

    [Fact]
    public void SongsFromDifferentArtistsRotateBeforeRepeats()
    {
        MixPick Song(int id, string artist) => new(id, "T", artist, artist, null, "CE", 10, false, id == 1, false, 0);
        var result = SmartMixService.Rotate([Song(1, "A"), Song(1, "A"), Song(2, "A"), Song(3, "B")], 0);
        Assert.Equal(new[] { 1, 3, 2 }, result.Select(p => p.Id));
    }
}

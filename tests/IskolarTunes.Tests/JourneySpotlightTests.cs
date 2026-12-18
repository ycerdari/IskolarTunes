using System.Security.Claims;
using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class JourneySpotlightTests
{
    [Fact]
    public async Task FairRotationDoesNotChangeTheWeeklySpotlight()
    {
        await using var db = CreateDatabase();
        var songs = new[] { AddSong(db, "First"), AddSong(db, "Second") };
        db.Users.Add(new ApplicationUser { Id = "listener" });
        db.UserSettings.Add(new UserSetting { UserId = "listener", Key = "fair", Value = "1" });
        foreach (var song in songs)
            db.TrackPlays.Add(new TrackPlay { Track = song, UserId = "listener" });
        await db.SaveChangesAsync();

        var first = await Discover(db);
        var leader = songs.Single(song => song.Id != first.Trending[0].Id);
        db.TrackPlays.Add(new TrackPlay { Track = leader, UserId = "listener" });
        await db.SaveChangesAsync();

        var home = await Discover(db);
        Assert.Equal(leader.Id, home.Spotlight!.Id);
        Assert.Contains(home.Queue, song => song.Id == leader.Id);
    }

    [Fact]
    public async Task SpotlightFallsBackToNewestPublicSongWhenWeeklyHistoryIsEmpty()
    {
        await using var db = CreateDatabase();
        var older = AddSong(db, "Earlier");
        older.UploadedAt = DateTime.UtcNow.AddDays(-12);
        var recent = AddSong(db, "Newest");
        recent.UploadedAt = DateTime.UtcNow.AddDays(-1);
        var draft = AddSong(db, "Draft");
        draft.Visibility = TrackVisibility.Draft;
        db.Users.Add(new ApplicationUser { Id = "listener" });
        db.TrackPlays.Add(new TrackPlay { Track = older, UserId = "listener", PlayedAt = DateTime.UtcNow.AddDays(-8) });
        db.TrackPlays.Add(new TrackPlay { Track = draft, UserId = "listener" });
        await db.SaveChangesAsync();

        var home = await Discover(db);
        Assert.Equal(recent.Id, home.Spotlight!.Id);
        Assert.DoesNotContain(home.Queue, song => song.Id == draft.Id);
    }

    [Fact]
    public async Task ListenAgainUsesOnlyTheListenersDistinctEligibleSongsAndRespectsPrivateMode()
    {
        await using var db = CreateDatabase();
        db.Users.AddRange(new ApplicationUser { Id = "listener" }, new ApplicationUser { Id = "other" });
        var earlier = AddSong(db, "Earlier");
        var latest = AddSong(db, "Latest");
        var hidden = AddSong(db, "Hidden");
        hidden.ActiveTakedownReportId = 12;
        var other = AddSong(db, "Other");
        foreach (var song in new[] { earlier, latest, latest, hidden, other })
            db.TrackPlays.Add(new TrackPlay { Track = song, UserId = song == other ? "other" : "listener",
                PlayedAt = song == earlier ? DateTime.UtcNow.AddDays(-1) : DateTime.UtcNow });
        await db.SaveChangesAsync();
        var home = await Discover(db);
        Assert.Equal(new[] { latest.Id, earlier.Id }, home.Recent.Select(t => t.Id));
        Assert.Single(home.Queue, t => t.Id == latest.Id);
        db.UserSettings.Add(new UserSetting { UserId = "listener", Key = "priv", Value = "1" });
        await db.SaveChangesAsync();
        Assert.Empty((await Discover(db)).Recent);
    }

    private static ApplicationDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Track AddSong(ApplicationDbContext db, string title)
    {
        var artist = new ApplicationUser { Id = title, FullName = title };
        artist.ArtistProfile = new ArtistProfile { User = artist, StageName = title, Status = ArtistStatus.Approved };
        var track = new Track { Uploader = artist, Title = title, AudioFilePath = "sample.wav", FileFormat = "wav" };
        db.Tracks.Add(track);
        return track;
    }

    private static async Task<HomeViewModel> Discover(ApplicationDbContext db)
    {
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "listener") }, "test");
        var controller = new HomeController(db, new UserSettingsService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
        var result = Assert.IsType<ViewResult>(await controller.Index(null, null));
        return Assert.IsType<HomeViewModel>(result.Model);
    }
}

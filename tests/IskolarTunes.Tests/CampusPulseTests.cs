using IskolarTunes.Services;
using IskolarTunes.Data;
using IskolarTunes.Controllers;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IskolarTunes.Tests;

public class CampusPulseTests
{
    [Fact]
    public void ResetsAtManilaMidnight()
    {
        var before = new DateTime(2026, 12, 8, 15, 59, 59, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 12, 8), CampusPulse.Day(before));
        Assert.Equal(new DateOnly(2026, 12, 9), CampusPulse.Day(before.AddSeconds(1)));
    }

    [Fact]
    public void SuppressesSmallPollsAndSmallVibes()
    {
        Assert.Empty(CampusPulse.Publish([new("chill", 9)]));
        Assert.Empty(CampusPulse.Publish([new("chill", 4), new("energy", 4), new("focus", 4)]));
        var shares = CampusPulse.Publish([new("chill", 6), new("energy", 4), new("unknown", 100)]);
        var share = Assert.Single(shares);
        Assert.Equal("chill", share.Vibe.Code);
        Assert.Equal(100, share.ApproximatePercent);
        Assert.DoesNotContain("Dance", CampusPulse.MixGenres(shares));
    }

    [Fact]
    public void LeadingVibesDetermineMixAndSharesAreRounded()
    {
        var shares = CampusPulse.Publish([new("chill", 11), new("energy", 7), new("focus", 5)]);
        Assert.Equal(new[] { 50, 30, 20 }, shares.Select(s => s.ApproximatePercent).ToArray());
        Assert.Contains("Acoustic", CampusPulse.MixGenres(shares));
        Assert.DoesNotContain("Dance", CampusPulse.MixGenres(shares));
        var ties = CampusPulse.Publish([new("chill", 5), new("energy", 5)]);
        Assert.Contains("Dance", CampusPulse.MixGenres(ties));
        Assert.Contains("Acoustic", CampusPulse.MixGenres(ties));
        Assert.Null(CampusPulse.Find("unlisted"));
    }

    [Fact]
    public async Task IndexFiltersOldVotesAndIneligibleMusic()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var today = CampusPulse.Day(DateTime.UtcNow);
        for (var i = 0; i < 11; i++)
        {
            var user = new ApplicationUser { Id = $"voter{i}", FullName = "Test listener" };
            db.Users.Add(user);
            db.CampusPulseVotes.Add(new CampusPulseVote { UserId = user.Id, User = user, ManilaDay = i == 10 ? today.AddDays(-1) : today,
                VibeCode = i == 10 ? "energy" : "chill" });
        }
        Track Song(string id, string genre, TrackVisibility visibility, bool explicitSong = false)
        {
            var user = new ApplicationUser { Id = id, FullName = id };
            user.ArtistProfile = new ArtistProfile { User = user, StageName = id, Status = ArtistStatus.Approved };
            var track = new Track { Uploader = user, Title = id, Genre = genre, AudioFilePath = "test.wav", Visibility = visibility, IsExplicit = explicitSong };
            db.Tracks.Add(track);
            return track;
        }
        var match = Song("match", "Acoustic", TrackVisibility.Public);
        Song("draft", "Acoustic", TrackVisibility.Draft);
        Song("unlisted", "Acoustic", TrackVisibility.Unlisted);
        Song("explicit", "Acoustic", TrackVisibility.Public, true);
        Song("other", "Dance", TrackVisibility.Public);
        await db.SaveChangesAsync();
        var controller = new CampusPulseController(db) { ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, "voter0") }, "test")) }
        }};
        var vm = Assert.IsType<CampusPulseViewModel>(Assert.IsType<ViewResult>(await controller.Index()).Model);
        Assert.True(vm.IsCommunityMix);
        Assert.Equal("chill", vm.MyVibe);
        Assert.Equal("chill", Assert.Single(vm.Shares).Vibe.Code);
        Assert.Equal(match.Id, Assert.Single(vm.Tracks).Id);
        Assert.IsType<BadRequestObjectResult>(await controller.Vote("invalid"));
    }
}

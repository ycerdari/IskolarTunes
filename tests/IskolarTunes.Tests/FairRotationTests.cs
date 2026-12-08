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

public class FairRotationTests
{
    private static readonly DateTime Day = new(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void OneSongPerArtist_ZeroPlaysAndNewestTieWin()
    {
        RotationCandidate[] candidates = [new(1, "a", "CCIS", 500, Day), new(2, "a", "CCIS", 0, Day.AddDays(-2)),
            new(3, "a", "CCIS", 0, Day), new(4, "b", "CAL", 0, Day)];
        var ids = FairRotation.Pick(candidates, Day);
        Assert.Equal(2, ids.Count);
        Assert.Contains(3, ids);
        Assert.Contains(4, ids);
        Assert.DoesNotContain(1, ids);
        Assert.DoesNotContain(2, ids);
    }

    [Fact]
    public void DailyWindowIsDeterministicCappedAndCoversEveryArtist()
    {
        var candidates = Enumerable.Range(1, 47).Select(i => new RotationCandidate(i, $"artist{i:00}",
            i % 2 == 0 ? "CCIS" : "CAL", i, Day)).ToArray();
        var today = FairRotation.Pick(candidates, Day);
        Assert.Equal(20, today.Count);
        Assert.Equal(20, today.Distinct().Count());
        Assert.Equal(today.ToArray(), FairRotation.Pick(candidates.Reverse(), Day).ToArray());
        Assert.NotEqual(today[0], FairRotation.Pick(candidates, Day.AddDays(1))[0]);
        var seen = Enumerable.Range(0, 10).SelectMany(i => FairRotation.Pick(candidates, Day.AddDays(i)).Take(5)).ToHashSet();
        Assert.Equal(47, seen.Count);
        Assert.Empty(FairRotation.Pick(Array.Empty<RotationCandidate>(), Day));
    }

    [Fact]
    public void CollegeInterleavingAndSmallCatalogueRotation()
    {
        var candidates = Enumerable.Range(1, 6).Select(i => new RotationCandidate(i, $"artist{i}",
            i <= 3 ? "CCIS" : "CAL", 0, Day)).ToArray();
        var ids = FairRotation.Pick(candidates, Day);
        for (var i = 1; i < ids.Count; i++) Assert.NotEqual(ids[i - 1] <= 3, ids[i] <= 3);
        var small = candidates.Take(5).ToArray();
        Assert.NotEqual(FairRotation.Pick(small, Day)[0], FairRotation.Pick(small, Day.AddDays(1))[0]);
    }

    [Fact]
    public async Task BlindPageHidesIdentityAndRejectsNonPublicOrOwnTracks()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Track Add(string artistId, string title, TrackVisibility visibility, ArtistStatus status = ArtistStatus.Approved)
        {
            var user = new ApplicationUser { Id = artistId, FullName = artistId };
            user.ArtistProfile = new ArtistProfile { User = user, StageName = artistId, Status = status };
            var track = new Track { Uploader = user, Title = title, Genre = "OPM", College = "CCIS", AudioFilePath = "test.wav", Visibility = visibility };
            db.Tracks.Add(track);
            return track;
        }
        var publicSong = Add("a", "Original", TrackVisibility.Public);
        var draft = Add("b", "Draft", TrackVisibility.Draft);
        var unlisted = Add("c", "Unlisted", TrackVisibility.Unlisted);
        var own = Add("listener", "Own", TrackVisibility.Public);
        var archived = Add("d", "Archived", TrackVisibility.Public);
        archived.AdminDeletedAt = Day;
        var filteredTrack = Add("filtered", "Filtered track", TrackVisibility.Public);
        filteredTrack.IsExplicit = true;
        db.UserSettings.Add(new UserSetting { UserId = "listener", Key = "expl", Value = "0" });
        await db.SaveChangesAsync();
        var controller = new UnheardController(db, new UserSettingsService(db)) { ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, "listener") }, "test")) }
        }};
        var hidden = Assert.IsType<UnheardViewModel>(Assert.IsType<ViewResult>(await controller.Index("OPM", "CCIS", null)).Model);
        Assert.Equal(publicSong.Id, hidden.TrackId);
        Assert.Null(hidden.Revealed);
        Assert.Equal(1, hidden.Count);
        Assert.Null(hidden.NextTrackId);
        var revealed = Assert.IsType<UnheardViewModel>(Assert.IsType<ViewResult>(await controller.Index(null, null, publicSong.Id, true)).Model);
        Assert.Equal("Original", revealed.Revealed!.Title);
        foreach (var track in new[] { draft, unlisted, own, archived, filteredTrack })
            Assert.IsType<NotFoundResult>(await controller.Index(null, null, track.Id, true));
        Assert.IsType<NotFoundResult>(await controller.Index("Jazz", null, publicSong.Id, true));
    }
}

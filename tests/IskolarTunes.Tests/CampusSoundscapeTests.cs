using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using IskolarTunes.Services;
using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class CampusSoundscapeTests
{
    [Theory]
    [InlineData("lagoon", "Inspired by the trees.", true)]
    [InlineData("invented-stop", "Story", false)]
    [InlineData("lagoon", "   ", false)]
    [InlineData("", "Old story", true)]
    public void FormRequiresKnownStopAndStory(string code, string story, bool valid)
    {
        var form = new CampusStoryForm { LandmarkCode = code, Story = story };
        var state = new ModelStateDictionary();
        form.NormalizeAndValidate(state);
        Assert.Equal(valid, state.IsValid);
        if (code == "") { Assert.Null(form.LandmarkCode); Assert.Null(form.Story); }
    }

    [Fact]
    public void FormRejectsOversizeStory()
    {
        var form = new CampusStoryForm { LandmarkCode = "lagoon", Story = new string('a', 501) };
        var state = new ModelStateDictionary();
        form.NormalizeAndValidate(state);
        Assert.False(state.IsValid);
    }

    [Fact]
    public async Task CampusShowsOnlyPublicApprovedVisibleTracksAndMatchingCounts()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options);
        var approved = Artist("approved", ArtistStatus.Approved);
        var pending = Artist("pending", ArtistStatus.Pending);
        var suspended = Artist("suspended", ArtistStatus.Approved);
        suspended.AdminSuspendedAt = DateTime.UtcNow;
        var archivedRelease = new Release { Title = "Archived album", Owner = approved, AdminDeletedAt = DateTime.UtcNow };
        var archived = TrackFor("archived", approved); archived.Release = archivedRelease;
        var removed = TrackFor("removed", approved); removed.AdminDeletedAt = DateTime.UtcNow;
        var draft = TrackFor("draft", approved); draft.Visibility = TrackVisibility.Draft;
        var unlisted = TrackFor("unlisted", approved); unlisted.Visibility = TrackVisibility.Unlisted;
        var other = TrackFor("other stop", approved); other.CampusLandmarkCode = "oval";
        var noStory = TrackFor("no story", approved); noStory.CampusStory = null;
        var restricted = TrackFor("restricted", approved);
        restricted.IsExplicit = true;
        db.Tracks.Add(restricted);
        db.UserSettings.Add(new UserSetting { User = new ApplicationUser { Id = "listener" }, Key = "expl", Value = "0" });
        db.Tracks.AddRange(TrackFor("visible", approved), TrackFor("pending", pending), TrackFor("suspended", suspended), archived, removed, draft, unlisted, other, noStory);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = new CampusController(db, new UserSettingsService(db))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "listener")], "test"))
            } }
        };
        var result = Assert.IsType<ViewResult>(await controller.Index("lagoon", int.MaxValue));
        var model = Assert.IsType<CampusSoundscapeViewModel>(result.Model);
        Assert.Equal("visible", Assert.Single(model.Tracks).Title);
        Assert.Equal(1, model.Stops.Single(stop => stop.Landmark.Code == "lagoon").TrackCount);
        Assert.Equal(1, model.Stops.Single(stop => stop.Landmark.Code == "oval").TrackCount);
        Assert.Equal(1, model.Page);
        Assert.IsType<NotFoundResult>(await controller.Index("invalid"));
    }

    private static ApplicationUser Artist(string id, ArtistStatus status) => new()
    {
        Id = id, FullName = id, ArtistProfile = new ArtistProfile { StageName = id, Status = status }
    };

    private static Track TrackFor(string title, ApplicationUser user) => new()
    {
        Title = title, Uploader = user, AudioFilePath = "test.wav", CampusLandmarkCode = "lagoon", CampusStory = "Campus memory."
    };
}

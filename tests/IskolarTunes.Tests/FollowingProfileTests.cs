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

public sealed class FollowingProfileTests
{
    [Fact]
    public async Task ProfileListsOnlyTheSignedInListenersEligibleFollows()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var listener = new ApplicationUser { Id = "listener", FullName = "Alex" };
        var roommate = new ApplicationUser { Id = "roommate" };
        var first = new ArtistProfile { User = new ApplicationUser(), StageName = "A", Status = ArtistStatus.Approved };
        var second = new ArtistProfile { User = new ApplicationUser(), StageName = "B", Status = ArtistStatus.Approved };
        var hidden = new ArtistProfile { User = new ApplicationUser(), StageName = "C", Status = ArtistStatus.Deactivated };
        db.Follows.AddRange(new Follow { User = listener, ArtistProfile = first },
            new Follow { User = roommate, ArtistProfile = second }, new Follow { User = listener, ArtistProfile = hidden });
        await db.SaveChangesAsync();

        var controller = new ProfileController(db, new FollowService(db, new NotificationService(db)))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        Assert.IsType<ChallengeResult>(await controller.Index());
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, listener.Id) }, "test"));
        var view = Assert.IsType<ViewResult>(await controller.Index());
        var model = Assert.IsType<FollowingProfileViewModel>(view.Model);
        Assert.Equal("Alex", model.DisplayName);
        Assert.Equal(1, model.FollowingCount);
        Assert.Equal(first.StageName, Assert.Single(model.Artists).StageName);
    }
}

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

public class DedicationCapsuleControllerTests
{
    [Fact]
    public async Task ListAndOpenAreOwnerScopedAndSealedMessagesAreUnavailable()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options);
        var today = CapsuleRules.ManilaDay(DateTimeOffset.UtcNow);
        var owner = new ApplicationUser { Id = "owner", FullName = "Owner" };
        var other = new ApplicationUser { Id = "other", FullName = "Other" };
        db.Users.AddRange(owner, other);
        db.DedicationCapsules.AddRange(
            new DedicationCapsule { Id = 1, Owner = owner, Label = "Sealed", Message = "secret", UnlockOnManila = today.AddDays(5), TrackId = 99 },
            new DedicationCapsule { Id = 2, Owner = owner, Label = "Ready", Message = "my letter", UnlockOnManila = today.AddDays(-1), TrackId = 99 },
            new DedicationCapsule { Id = 3, Owner = other, Label = "Other", Message = "another letter", UnlockOnManila = today.AddDays(-1), TrackId = 99 });
        await db.SaveChangesAsync();
        var controller = new DedicationCapsuleController(db, new UserSettingsService(db))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "owner") }, "test"))
            }}
        };
        var list = Assert.IsType<CapsuleListViewModel>(Assert.IsType<ViewResult>(await controller.Index()).Model);
        Assert.Equal(new[] { 2, 1 }, list.Capsules.Select(c => c.Id));
        Assert.False(list.Capsules.Single(c => c.Id == 1).IsUnlocked);
        Assert.IsType<NotFoundResult>(await controller.Open(1));
        Assert.IsType<NotFoundResult>(await controller.Open(3));
        Assert.IsType<NotFoundResult>(await controller.Delete(3));
        var opened = Assert.IsType<CapsuleOpenViewModel>(Assert.IsType<ViewResult>(await controller.Open(2)).Model);
        Assert.Equal("my letter", opened.Message);
        Assert.Null(opened.Track);
    }
}

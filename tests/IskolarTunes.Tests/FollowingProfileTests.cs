using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public sealed class FollowingProfileTests
{
    private static ListenerProfileService Service(ApplicationDbContext db) =>
        new(db, new UserSettingsService(db), new FollowService(db, new NotificationService(db)));

    private static ApplicationDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task ProfileListsOnlyTheViewedListenersApprovedFollows()
    {
        await using var db = NewDb();
        var listener = new ApplicationUser { Id = "listener", FullName = "Alex" };
        var first = new ArtistProfile { User = new ApplicationUser(), StageName = "A", Status = ArtistStatus.Approved };
        var hidden = new ArtistProfile { User = new ApplicationUser(), StageName = "C", Status = ArtistStatus.Deactivated };
        db.Follows.AddRange(new Follow { User = listener, ArtistProfile = first },
            new Follow { User = listener, ArtistProfile = hidden });
        await db.SaveChangesAsync();

        var model = await Service(db).GetAsync("listener", "listener");

        Assert.NotNull(model);
        Assert.Equal("Alex", model!.DisplayName);
        Assert.Equal(1, model.FollowingCount);
        Assert.Equal("A", Assert.Single(model.Following).StageName);
    }

    [Fact]
    public async Task PrivateProfileHidesEverythingFromOthersButNotFromTheOwner()
    {
        await using var db = NewDb();
        db.Users.Add(new ApplicationUser { Id = "owner", FullName = "Sam" });
        db.UserSettings.Add(new UserSetting { UserId = "owner", Key = "vis", Value = "1" });
        await db.SaveChangesAsync();

        var asStranger = await Service(db).GetAsync("owner", "stranger");
        Assert.True(asStranger!.IsPrivate);
        Assert.Empty(asStranger.Tiles);
        Assert.False(asStranger.ShowRecent);
        Assert.Equal("Listener", asStranger.DisplayName);   // full name is not public

        var asOwner = await Service(db).GetAsync("owner", "owner");
        Assert.False(asOwner!.IsPrivate);
        Assert.Equal("Sam", asOwner.DisplayName);
        Assert.True(asOwner.ShowRecent);
    }

    [Fact]
    public async Task SuspendedListenerHasNoPublicProfile()
    {
        await using var db = NewDb();
        db.Users.Add(new ApplicationUser { Id = "gone", FullName = "Gone", AdminSuspendedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        Assert.Null(await Service(db).GetAsync("gone", "someone-else"));
    }
}
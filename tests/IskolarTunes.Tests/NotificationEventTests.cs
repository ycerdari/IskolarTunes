using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public sealed class NotificationEventTests
{
    private static ApplicationDbContext Database() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task OnlyUniqueConsentingDedicationRecipientIsNotified()
    {
        await using var db = Database();
        var service = new NotificationService(db);
        var recipient = new ApplicationUser { Id = "listener", FullName = "Alex Ramos" };
        var other = new ApplicationUser { Id = "another", FullName = recipient.FullName };
        db.Users.AddRange(recipient, other);
        await db.SaveChangesAsync();
        var note = new Dedication { Id = 41, ToName = "Alex Ramos", FromName = "Private sender", IsAnonymous = true };

        await service.AddDedicationAsync(note);
        await db.SaveChangesAsync();
        Assert.Empty(await db.Notifications.ToListAsync());
        note.RecipientUserId = recipient.Id; // Identical names cannot redirect the alert.
        var receive = new UserSetting { UserId = recipient.Id, Key = "recv", Value = "0" };
        db.UserSettings.Add(receive);
        await db.SaveChangesAsync();
        Assert.False(await service.CanReceiveDedicationAsync(recipient.Id));
        await service.AddDedicationAsync(note);
        await db.SaveChangesAsync();
        Assert.Empty(await db.Notifications.ToListAsync());

        receive.Value = "1";
        var alerts = new UserSetting { UserId = recipient.Id, Key = "nded", Value = "0" };
        db.UserSettings.Add(alerts);
        await db.SaveChangesAsync();
        Assert.True(await service.CanReceiveDedicationAsync(recipient.Id));
        await service.AddDedicationAsync(note);
        await db.SaveChangesAsync();
        Assert.Empty(await db.Notifications.ToListAsync());

        alerts.Value = "1";
        await db.SaveChangesAsync();
        await service.AddDedicationAsync(note);
        await db.SaveChangesAsync();
        var notification = Assert.Single(await db.Notifications.ToListAsync());
        Assert.Equal(recipient.Id, notification.UserId);
        Assert.Equal("Anonymous", notification.ActorName);
        Assert.Equal(NotificationTargetType.Dedication, notification.TargetType);
        Assert.Equal("41", notification.TargetId);
    }

    [Fact]
    public async Task FollowBackRequiresAnApprovedArtistAndPrivateListenerNamesStayPrivate()
    {
        await using var db = Database();
        var actor = new ApplicationUser { Id = "follower", FullName = "Listener Name" };
        var artist = new ApplicationUser { Id = "performer" };
        artist.ArtistProfile = new ArtistProfile { StageName = "Performer", Status = ArtistStatus.Approved };
        db.Users.AddRange(actor, artist);
        db.UserSettings.Add(new UserSetting { UserId = actor.Id, Key = "vis", Value = "1" });
        await db.SaveChangesAsync();
        var service = new NotificationService(db);
        var fromListener = await service.AddFollowAsync(actor.Id, artist.Id);
        Assert.NotNull(fromListener);
        Assert.Equal("A listener", fromListener.ActorName);
        Assert.Equal(NotificationTargetType.None, fromListener.TargetType);
        Assert.Null(fromListener.TargetId);

        actor.ArtistProfile = new ArtistProfile { StageName = "Backbeat", Status = ArtistStatus.Approved };
        await db.SaveChangesAsync();
        var fromArtist = await service.AddFollowAsync(actor.Id, artist.Id);
        Assert.NotNull(fromArtist);
        Assert.Equal("Backbeat", fromArtist.ActorName);
        Assert.Equal(NotificationTargetType.Artist, fromArtist.TargetType);
        Assert.Equal(actor.Id, fromArtist.TargetId);
    }

    [Fact]
    public async Task GigAndArtistApplicationEventsSelectEligibleRecipients()
    {
        await using var db = Database();
        var artist = new ApplicationUser { Id = "artist" };
        artist.ArtistProfile = new ArtistProfile { StageName = "Performer", Status = ArtistStatus.Approved };
        var available = new ApplicationUser { Id = "available" };
        var optedOut = new ApplicationUser { Id = "opted-out" };
        var suspended = new ApplicationUser { Id = "suspended", AdminSuspendedAt = DateTime.UtcNow };
        var admin = new IdentityRole(RoleNames.Admin);
        db.Users.AddRange(artist, available, optedOut, suspended);
        db.Roles.Add(admin);
        await db.SaveChangesAsync();
        foreach (var user in new[] { available, optedOut, suspended })
            db.Follows.Add(new Follow { UserId = user.Id, ArtistProfileId = artist.ArtistProfile.Id });
        foreach (var user in new[] { available, suspended })
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = admin.Id });
        db.UserSettings.Add(new UserSetting { UserId = optedOut.Id, Key = "ngig", Value = "0" });
        await db.SaveChangesAsync();

        var service = new NotificationService(db);
        await service.AddGigAsync(artist.Id, "Gig tomorrow");
        await service.AddArtistApplicationAsync("New artist");
        await db.SaveChangesAsync();
        var rows = await db.Notifications.ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(available.Id, row.UserId));
        Assert.Contains(rows, row => row.Type == NotificationType.Gig && row.TargetId == artist.Id);
        Assert.Contains(rows, row => row.Type == NotificationType.System);
    }
}

using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class NotificationInboxTests
{
    [Fact]
    public async Task InboxAndReadChangesAreScopedToTheRecipientAndExcludeRemovedMessages()
    {
        await using var db = Database();
        var own = new ApplicationUser { Id = "listener" };
        var other = new ApplicationUser { Id = "artist" };
        var unread = new Notification { User = own, Type = NotificationType.System };
        var removed = new Notification { User = own, IsDeleted = true };
        var foreign = new Notification { User = other };
        db.Notifications.AddRange(unread, removed, foreign, new Notification { User = own, IsRead = true });
        await db.SaveChangesAsync();
        var inbox = Inbox(db);

        var panel = await inbox.PageAsync(own.Id, "unread", 1);
        Assert.Equal(unread.Id, Assert.Single(panel.Items).Id);
        Assert.Equal(1, panel.UnreadCount);
        Assert.Null(await inbox.MarkAsync(own.Id, foreign.Id, true));
        Assert.Null(await inbox.MarkAsync(own.Id, removed.Id, true));
        Assert.True((await inbox.MarkAsync(own.Id, unread.Id, true))!.IsRead);
        Assert.Equal(0, await inbox.UnreadCountAsync(own.Id));
        Assert.Equal(1, await inbox.UnreadCountAsync(other.Id));
        Assert.False((await inbox.MarkAsync(own.Id, unread.Id, false))!.IsRead);
        own.AdminSuspendedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.Equal(0, await inbox.UnreadCountAsync(own.Id));
        Assert.Null(await inbox.MarkAsync(own.Id, unread.Id, true));
        own.AdminSuspendedAt = null;
        await db.SaveChangesAsync();
        Assert.Equal(1, await inbox.UnreadCountAsync(own.Id));
    }

    [Fact]
    public async Task ReleaseTargetIsResolvedAgainstCurrentPublicationStatus()
    {
        await using var db = Database();
        var artist = new ApplicationUser { Id = "artist" };
        artist.ArtistProfile = new ArtistProfile { User = artist, StageName = "Stage", Status = ArtistStatus.Approved };
        var song = new Track { Id = 7, Uploader = artist, Title = "New song", FileFormat = "wav",
            AudioFilePath = "sample.wav", DurationSeconds = 200, College = "CCIS" };
        var listener = new ApplicationUser { Id = "listener" };
        db.TrackLikes.Add(new TrackLike { Track = song, User = listener });
        await db.SaveChangesAsync();
        var note = new Notification { UserId = listener.Id, TargetType = NotificationTargetType.Track, TargetId = "7" };
        var inbox = Inbox(db);
        var target = await inbox.GetTargetAsync(note);
        Assert.NotNull(target);
        Assert.Equal(artist.Id, target.ArtistUserId);
        Assert.Equal("New song", target.Title);
        Assert.Equal(200, target.Duration);
        Assert.True(target.Liked);
        Assert.Equal(1, target.Likes);
        Assert.Null(target.ReleaseId);
        var release = new Release { Id = 21, Owner = artist, Title = "Matching release" };
        db.Releases.Add(release);
        song.Release = release;
        await db.SaveChangesAsync();
        Assert.Equal(release.Id, (await inbox.GetTargetAsync(note))?.ReleaseId);
        release.AdminDeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.Null(await inbox.GetTargetAsync(note));
        release.AdminDeletedAt = null;
        song.Visibility = TrackVisibility.Draft;
        await db.SaveChangesAsync();
        Assert.Null(await inbox.GetTargetAsync(note));
    }

    [Fact]
    public async Task ArtistAndListenerCountsAndUpdatesStaySeparateForTheSameAccount()
    {
        await using var db = Database();
        var owner = new ApplicationUser { Id = "owner" };
        var legacy = new Notification { User = owner, Type = NotificationType.System,
            ActorName = "IskolarTunes", Text = "Your artist request was approved. You can now upload songs." };
        var release = new Notification { User = owner, Type = NotificationType.Release };
        db.Notifications.AddRange(legacy, release, new Notification { User = owner, Type = NotificationType.Follow },
            new Notification { User = owner, Type = NotificationType.Dedication },
            new Notification { User = owner, Type = NotificationType.System, Text = "Account updated" });
        await db.SaveChangesAsync();
        await new NotificationService(db).AddArtistReviewAsync(owner.Id, false);
        await db.SaveChangesAsync();

        var inbox = Inbox(db);
        var studio = await inbox.PageAsync(owner.Id, "all", 1, InboxScope.Studio);
        Assert.Equal(3, studio.UnreadCount);
        Assert.Contains(studio.Items, item => item.Id == legacy.Id);
        Assert.Contains(studio.Items, item => item.Type == NotificationType.ArtistReview);
        Assert.DoesNotContain(studio.Items, item => item.Id == release.Id);
        Assert.Null(await inbox.MarkAsync(owner.Id, legacy.Id, true));
        Assert.Null(await inbox.MarkAsync(owner.Id, release.Id, true, InboxScope.Studio));
        Assert.Null(await inbox.MarkAsync("other", legacy.Id, true, InboxScope.Studio));
        Assert.NotNull(await inbox.MarkAsync(owner.Id, legacy.Id, true, InboxScope.Studio));
        Assert.Equal(2, await inbox.UnreadCountAsync(owner.Id, InboxScope.Studio));
        Assert.Equal(3, await inbox.UnreadCountAsync(owner.Id));
    }

    private static NotificationInboxService Inbox(ApplicationDbContext db) => new(db, new FollowService(db, new NotificationService(db)));

    private static ApplicationDbContext Database() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
}

using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace IskolarTunes.Tests;

internal static class AccountCleanupTests
{
    internal static async Task VerifyAsync(ApplicationDbContext db)
    {
        await db.Database.MigrateAsync();
        var owner = new ApplicationUser { Id = "deleting" };
        var other = new ApplicationUser { Id = "remaining" };
        var release = new Release { Owner = owner, Title = "Archived", AdminDeletedAt = DateTime.UtcNow };
        var song = new Track { Title = "Trash", Uploader = owner, Release = release, OwnerDeletedAt = DateTime.UtcNow,
            AudioFilePath = $"{Guid.NewGuid():N}.mp3", CoverImagePath = $"{Guid.NewGuid():N}.jpg" };
        var shared = new Track { Title = "Other", Uploader = other, AdminDeletedAt = DateTime.UtcNow,
            AudioFilePath = $"{Guid.NewGuid():N}.mp3" };
        db.Tracks.AddRange(song, shared, new Track { Title = "Uses same file", Uploader = owner,
            AudioFilePath = shared.AudioFilePath, AdminDeletedAt = DateTime.UtcNow });
        // The SQL foreign keys also protect hidden playlists and collaboration projects.
        db.PlaylistGuests.Add(new PlaylistGuest { User = owner,
            Playlist = new Playlist { Name = "Hidden share", Owner = other, AdminDeletedAt = DateTime.UtcNow } });
        db.CollaborationApplications.Add(new CollaborationApplication { Applicant = owner,
            Request = new CollaborationRequest { Owner = new ApplicationUser { Id = "retired", AdminArchivedAt = DateTime.UtcNow } } });
        db.TrackLikes.Add(new TrackLike { Track = shared, User = owner });
        db.TrackPlays.Add(new TrackPlay { Track = shared, User = owner });
        db.LibrarySavedReleases.Add(new LibrarySavedRelease { User = other, Release = release });
        db.FolderItems.Add(new FolderItem { Folder = new Folder { Name = "Mine", Owner = other }, Track = song });
        db.FolderItems.Add(new FolderItem { Folder = new Folder { Name = "Hidden", Owner = owner,
            AdminDeletedAt = DateTime.UtcNow }, Track = shared });
        db.Dedications.Add(new Dedication { Track = song, FromUser = other, RecipientUserId = owner.Id,
            Message = "Preserve", ToName = "QA", FromName = "Friend" });
        db.TakedownReports.Add(new TakedownReport { Track = song, Reason = "Review" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var cleanup = new AccountCleanup(db, new DedicationService(db, new NotificationService(db)));
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            Assert.False(await cleanup.RemoveRelatedAsync(owner.Id));
            Assert.Empty(await db.TrackMediaRemovals.ToListAsync());
        }
        await db.TakedownReports.ExecuteUpdateAsync(set => set.SetProperty(r => r.Status, ModerationReportStatus.ActionTaken));
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            Assert.True(await cleanup.RemoveRelatedAsync(owner.Id));
            Assert.Equal(2, await db.TrackMediaRemovals.CountAsync());
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        Assert.Equal(3, await db.Tracks.IgnoreQueryFilters().CountAsync());
        Assert.Empty(await db.TrackMediaRemovals.ToListAsync());

        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            Assert.True(await cleanup.RemoveRelatedAsync(owner.Id));
            Assert.Equal(1, await db.Users.Where(u => u.Id == owner.Id).ExecuteDeleteAsync());
            await tx.CommitAsync();
        }
        Assert.Empty(await db.PlaylistGuests.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.CollaborationApplications.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(shared.Id, (await db.Tracks.IgnoreQueryFilters().SingleAsync()).Id);
        Assert.Equal(other.Id, (await db.Users.SingleAsync()).Id);
        Assert.Equal(other.Id, (await db.Folders.SingleAsync()).OwnerId);
        var note = await db.Dedications.IgnoreQueryFilters().SingleAsync();
        Assert.True(note.IsHidden);
        Assert.Null(note.TrackId);
        Assert.Null(note.RecipientUserId);

        var root = Directory.CreateTempSubdirectory("account-cleanup-");
        try
        {
            var audio = root.CreateSubdirectory("audio").FullName;
            var original = Path.Combine(audio, song.AudioFilePath);
            var variant = Path.Combine(root.CreateSubdirectory("variants").FullName, AudioVariants.Name(song.AudioFilePath));
            var cover = Path.Combine(root.CreateSubdirectory("covers").FullName, song.CoverImagePath);
            var keep = Path.Combine(audio, shared.AudioFilePath);
            foreach (var file in new[] { original, variant, keep }) await File.WriteAllTextAsync(file, "fixture");
            Directory.CreateDirectory(cover); // A blocked file operation must leave a retryable job.
            await TrackRecovery.CleanDeletedAccountsAsync(db, root.FullName, NullLogger.Instance, owner.Id);
            Assert.False(File.Exists(original));
            Assert.False(File.Exists(variant));
            Assert.True(File.Exists(keep));
            Assert.Equal(1, await db.TrackMediaRemovals.CountAsync());
            Directory.Delete(cover);
            await File.WriteAllTextAsync(cover, "fixture");
            for (var i = 0; i < 26; i++)
                db.TrackMediaRemovals.Add(new TrackMediaRemoval { OwnerId = owner.Id, AudioName = $"{Guid.NewGuid():N}.mp3" });
            db.TrackMediaRemovals.Add(new TrackMediaRemoval { OwnerId = other.Id, AudioName = "keep" });
            await db.SaveChangesAsync();
            await TrackRecovery.CleanDeletedAccountsAsync(db, root.FullName, NullLogger.Instance);
            Assert.False(File.Exists(cover));
            Assert.Equal(other.Id, (await db.TrackMediaRemovals.SingleAsync()).OwnerId);
        }
        finally { root.Delete(true); }
    }
}

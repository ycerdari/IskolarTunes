using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace IskolarTunes.Tests;

public class TrackRecoveryTests
{
    private static DbContextOptions<ApplicationDbContext> Options() =>
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;

    private static async Task<TrackRecovery> Seed(ApplicationDbContext db)
    {
        var artist = new ApplicationUser { Id = "owner", ArtistProfile = new ArtistProfile
            { StageName = "Artist", Status = ArtistStatus.Approved } };
        var listener = new ApplicationUser { Id = "listener" };
        var song = new Track { Id = 8, Uploader = artist, Title = "Song", AudioFilePath = "song.mp3",
            FileFormat = "mp3", CoverImagePath = "art.jpg" };
        db.PlaylistTracks.Add(new PlaylistTrack { Playlist = new Playlist { Name = "Road", Owner = listener }, Track = song, Position = 6 });
        db.TrackLikes.Add(new TrackLike { Track = song, User = listener });
        db.TrackPlays.Add(new TrackPlay { Track = song, User = listener });
        db.FolderItems.Add(new FolderItem { Track = song, Folder = new Folder { Owner = listener, Name = "Saved" } });
        db.Dedications.Add(new Dedication { Track = song, Message = "Hi", FromName = "A", ToName = "B" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return new TrackRecovery(db, TimeProvider.System, new DedicationService(db, new NotificationService(db)));
    }

    [Fact]
    public async Task TrashIsPrivateAndRestorationPreservesLibraryAndFilesAsDraft()
    {
        await using var db = new ApplicationDbContext(Options());
        var recovery = await Seed(db);
        Assert.False(await recovery.MoveAsync("other", 8));
        Assert.True(await recovery.MoveAsync("owner", 8));
        db.ChangeTracker.Clear();
        Assert.False(await db.Tracks.AnyAsync());
        Assert.False(await db.PlaylistTracks.AnyAsync());
        Assert.False(await db.TrackLikes.AnyAsync());
        Assert.False(await db.TrackPlays.AnyAsync());
        Assert.False(await db.FolderItems.AnyAsync());
        Assert.False(await db.Dedications.AnyAsync());
        Assert.False(await recovery.Trash("other").AnyAsync());
        var stamp = (await recovery.Trash("owner").SingleAsync()).OwnerDeletedAt!.Value.Ticks;
        Assert.False(await recovery.RestoreAsync("other", 8, stamp));
        Assert.False(await recovery.RestoreAsync("owner", 8, stamp - 1));
        Assert.False(await recovery.PermanentlyDeleteAsync("owner", 8, stamp, "DELETE 8"));
        Assert.False(await db.TrackMediaRemovals.AnyAsync());
        Assert.True(await recovery.RestoreAsync("owner", 8, stamp));
        db.ChangeTracker.Clear();
        var restored = await db.Tracks.SingleAsync();
        Assert.Equal(TrackVisibility.Draft, restored.Visibility);
        Assert.False(await db.Tracks.PublicTracks().AnyAsync());
        Assert.Equal("song.mp3", restored.AudioFilePath);
        Assert.Equal("art.jpg", restored.CoverImagePath);
        Assert.Equal(6, (await db.PlaylistTracks.SingleAsync()).Position);
        Assert.True(await db.TrackLikes.AnyAsync());
        Assert.True(await db.TrackPlays.AnyAsync());
        Assert.True(await db.FolderItems.AnyAsync());
        Assert.Equal(8, (await db.Dedications.SingleAsync()).TrackId);
    }

    [Theory]
    [InlineData("moderation")]
    [InlineData("archive")]
    [InlineData("suspended")]
    [InlineData("transfer")]
    public async Task OwnerCannotUndoAdministrativeChanges(string restriction)
    {
        await using var db = new ApplicationDbContext(Options());
        var recovery = await Seed(db);
        await recovery.MoveAsync("owner", 8);
        var item = await recovery.Trash("owner").Include(t => t.Uploader).SingleAsync();
        var stamp = item.OwnerDeletedAt!.Value.Ticks;
        if (restriction == "moderation") item.ActiveTakedownReportId = 1;
        if (restriction == "archive") item.AdminDeletedAt = DateTime.UtcNow;
        if (restriction == "suspended") item.Uploader!.AdminSuspendedAt = DateTime.UtcNow;
        if (restriction == "transfer") item.UploaderId = "listener";
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.False(await recovery.RestoreAsync("owner", 8, stamp));
    }

    [Fact]
    public async Task ConcurrentPublicationFailsAfterMoveToTrash()
    {
        var options = Options();
        await using var db = new ApplicationDbContext(options);
        var recovery = await Seed(db);
        await using var stale = new ApplicationDbContext(options);
        var track = await stale.Tracks.SingleAsync();
        await recovery.MoveAsync("owner", 8);
        track.Visibility = TrackVisibility.Unlisted;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
    }

    [Fact]
    public async Task ReportAndIncorrectConfirmationBlockPermanentDeletionAfterRetention()
    {
        await using var db = new ApplicationDbContext(Options());
        var recovery = await Seed(db);
        var track = await db.Tracks.SingleAsync();
        track.OwnerDeletedAt = DateTime.UtcNow.AddDays(-31);
        db.TakedownReports.Add(new TakedownReport { Track = track, Reason = "Pending review" });
        await db.SaveChangesAsync();
        long stamp = track.OwnerDeletedAt.Value.Ticks;
        Assert.False(await recovery.PermanentlyDeleteAsync("owner", 8, stamp, "DELETE 9"));
        Assert.False(await recovery.PermanentlyDeleteAsync("other", 8, stamp, "DELETE 8"));
        Assert.False(await recovery.PermanentlyDeleteAsync("owner", 8, stamp, "DELETE 8"));
        Assert.True(await recovery.RestoreAsync("owner", 8, stamp));
    }

    [Theory]
    [InlineData("legacy.mp3", false)]
    [InlineData("../audio.mp3", false)]
    [InlineData("11111111111111111111111111111111.mp3", true)]
    [InlineData("11111111111111111111111111111111.jpg", true)]
    [InlineData("11111111111111111111111111111111.mp3.bak", false)]
    public void OnlyGeneratedLeafNamesAreCleanupCandidates(string name, bool allowed) =>
        Assert.Equal(allowed, TrackRecovery.GeneratedName(name));
}

using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IskolarTunes.Tests;

public sealed class DedicationSqlFactAttribute : FactAttribute
{
    public DedicationSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ISKOLARTUNES_SQL_TEST_CONNECTION")))
            Skip = "Requires a disposable local SQL Server (ISKOLARTUNES_SQL_TEST_CONNECTION).";
    }
}

public class DedicationSqlMigrationTests
{
    [DedicationSqlFact]
    public Task UpgradePreservesExistingNotesAndDeletedNotesCannotEvadeLimitsOrBlockTrackDeletion() =>
        WithFreshDatabaseAsync(VerifyMigrationAsync);

    [DedicationSqlFact]
    public Task AccountDeletionIncludesArchivedReferencesAndRetriesMediaOnlyAfterCommit() =>
        WithFreshDatabaseAsync(AccountCleanupTests.VerifyAsync);

    [DedicationSqlFact]
    public Task VisibilityFiltersAndExplicitProfileDefaultsSurviveSqlRoundTrips() =>
        WithFreshDatabaseAsync(VisibilityFilterTests.VerifySqlAsync);

    internal static async Task WithFreshDatabaseAsync(Func<ApplicationDbContext, Task> verify)
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("ISKOLARTUNES_SQL_TEST_CONNECTION")!);
        // Never accept a remote or production database, even when misconfigured.
        Assert.Equal("127.0.0.1,1433", connection.DataSource);
        Assert.Equal("IskolarTunesDedicationsTest", connection.InitialCatalog);
        // A previous run leaves data that deliberately prevents a downgrade.
        // Only migrate and remove this run's private database, never the supplied one.
        connection.InitialCatalog += "_" + Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection.ConnectionString).Options;
        await using var db = new ApplicationDbContext(options);
        try
        {
            await verify(db);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task VerifyMigrationAsync(ApplicationDbContext db)
    {
        const string baseline = "20261213095313_AddPlayerPhasesSixToTen";
        const string scrapbook = "20261217230300_AddDedicationScrapbook";
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(baseline);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Dedications (FromName, IsAnonymous, ToName, Message, IsHidden, CreatedAt)
            VALUES (N'Original sender', 0, N'Original recipient', N'Legacy note', 0, SYSUTCDATETIME())
            """);
        await migrator.MigrateAsync();
        var legacy = await db.Dedications.IgnoreQueryFilters().SingleAsync(d => d.Message == "Legacy note");
        Assert.Equal("Public", legacy.Privacy);
        Assert.Equal("notebook", legacy.PaperTemplate);
        Assert.Equal("cream", legacy.PaperColor);
        Assert.Equal("diary", legacy.Handwriting);
        Assert.Equal("heart", legacy.Sticker);
        Assert.False(legacy.IsArchived);
        Assert.Null(legacy.ShareToken);
        Assert.Null(legacy.OwnerDeletedAt);
        Assert.Null(legacy.UpdatedAt);
        Assert.Null(legacy.RecipientUserId);

        var poster = new ApplicationUser { Id = "migration-test-poster" };
        var artist = new ApplicationUser { Id = "migration-test-artist" };
        artist.ArtistProfile = new ArtistProfile { User = artist, StageName = "Test artist", Status = ArtistStatus.Approved };
        var track = new Track { Title = "Test song", Uploader = artist, FileFormat = "mp3", AudioFilePath = "test.mp3" };
        db.Users.Add(poster);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var content = new AdminContentService(db, new NotificationService(db));
            Assert.Null(await content.SetDeletedAsync("tracks", track.Id, true, "test-admin", "Rollback check"));
            Assert.True(await db.AdminAuditEntries.AnyAsync(e => e.Reason == "Rollback check"));
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        Assert.True(await db.Tracks.AnyAsync(t => t.Id == track.Id));
        Assert.False(await db.AdminAuditEntries.AnyAsync(e => e.Reason == "Rollback check"));
        await DatabaseOptimizationTests.VerifySqlReadsAsync(db, poster.Id, track.Id);
        await StudioLibraryTests.VerifySqlAsync(db, artist.Id, poster.Id, track.Id);
        await AdminConsoleTests.VerifySqlAsync(db, artist.Id, track.Id);
        var service = new DedicationService(db, new NotificationService(db));
        Assert.NotEqual(await service.CodeAsync(artist.Id), await service.CodeAsync(poster.Id));
        var addressed = await service.CreateAsync(artist.Id, "Campus", track.Id, "Welcome", null, true,
            recipientCode: (await service.CodeAsync(poster.Id)).ToString("N"));
        Assert.True(addressed.Ok, addressed.Message);
        var delivered = Assert.Single(await service.GetWallAsync(poster.Id, "for-you"));
        Assert.True(await service.SetControlAsync(poster.Id, delivered.Id, "block", null));
        Assert.Empty(await service.GetWallAsync(poster.Id, "for-you"));
        var rule = Assert.Single(await service.ControlsAsync(poster.Id));
        Assert.False(await service.SetControlAsync(artist.Id, rule.Id, "undo", null));
        Assert.True(await service.SetControlAsync(poster.Id, rule.Id, "undo", null));
        Assert.Single(await service.GetWallAsync(poster.Id, "for-you"));
        // Remove only the added fixture before exercising the existing downgrade tests.
        await db.Dedications.Where(d => d.Id == delivered.Id).ExecuteDeleteAsync();
        db.ChangeTracker.Clear();
        for (var i = 0; i < 5; i++)
        {
            var created = await service.CreateAsync(poster.Id, "Test recipient", track.Id, "Test message", null, false, privacy: "Private");
            Assert.True(created.Ok, created.Message);
            Assert.True((await service.DeleteOwnAsync(created.Id!.Value, poster.Id)).Ok);
        }
        var limited = await service.CreateAsync(poster.Id, "Test recipient", track.Id, "Test message", null, false);
        Assert.Equal(429, limited.StatusCode);
        Assert.Equal(5, await service.HideForTrackAsync(track.Id));
        db.ChangeTracker.Clear();
        Assert.Equal(5, await db.Dedications.IgnoreQueryFilters().CountAsync(d =>
            d.FromUserId == poster.Id && d.TrackId == null && d.IsHidden && d.OwnerDeletedAt != null));
        await db.Tracks.Where(t => t.Id == track.Id).ExecuteDeleteAsync();

        await VerifyRecoveryAsync(db, artist.Id, poster.Id);

        // Simulate a track that was returned to public after a legacy takedown.
        var legacySong = new Track { Title = "Legacy", UploaderId = artist.Id, FileFormat = "mp3", AudioFilePath = "legacy.mp3" };
        db.TakedownReports.Add(new TakedownReport { Track = legacySong, Status = ModerationReportStatus.ActionTaken, Reason = "Legacy decision" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await migrator.MigrateAsync(scrapbook);
        await migrator.MigrateAsync();
        Assert.False(await db.Tracks.AnyAsync(t => t.Id == legacySong.Id));
        var locked = await db.Tracks.IgnoreQueryFilters().SingleAsync(t => t.Id == legacySong.Id);
        Assert.Equal(TrackVisibility.Draft, locked.Visibility);
        Assert.NotNull(locked.ActiveTakedownReportId);
        await migrator.MigrateAsync(baseline);
        await migrator.MigrateAsync();
        Assert.Contains(scrapbook, await db.Database.GetAppliedMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(1, await db.Dedications.IgnoreQueryFilters().CountAsync(d => d.Message == "Legacy note"));

        db.ChangeTracker.Clear();
        var accounts = new ArtistAccountService(db, new NotificationService(db));
        var preserved = await accounts.GetApplicationAsync(artist.Id);
        Assert.NotNull(preserved);
        Assert.Equal(ArtistStatus.Approved, preserved.Status);
        Assert.False(preserved.IsVerified);
        Assert.Null(preserved.SubmissionId);

        // A legacy or transfer-created pending profile can supply evidence exactly once.
        db.ArtistProfiles.Add(new ArtistProfile { UserId = poster.Id, StageName = "Legacy pending" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var sample = new ArtistEvidence { SampleUrl = "https://example.org/demo",
            Contribution = "I composed the melody of this song.", RightsConfirmed = true };
        Assert.False(await accounts.ReapplyAsync(artist.Id, null, sample));
        Assert.True(await accounts.ReapplyAsync(poster.Id, null, sample));
        var submitted = await accounts.GetApplicationAsync(poster.Id);
        Assert.NotNull(submitted?.SubmissionId);
        Assert.False(await accounts.ReapplyAsync(poster.Id, null, sample));
        Assert.False(await accounts.ReapplyAsync(poster.Id, submitted.SubmissionId, sample));
        var blocked = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync("20261218070000_AddTrackRecovery"));
        Assert.Equal(51000, blocked.Number);
        Assert.Equal(submitted.SubmissionId, (await accounts.GetApplicationAsync(poster.Id))?.SubmissionId);
    }

    private sealed class RecoveryClock : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private static async Task VerifyRecoveryAsync(ApplicationDbContext db, string owner, string listener)
    {
        var root = Directory.CreateTempSubdirectory("track-recovery-");
        try
        {
            var clock = new RecoveryClock();
            var recovery = new TrackRecovery(db, clock, new DedicationService(db, new NotificationService(db)));
            var audio = $"{Guid.NewGuid():N}.mp3";
            var cover = $"{Guid.NewGuid():N}.jpg";
            var original = Path.Combine(root.CreateSubdirectory("audio").FullName, audio);
            var artwork = Path.Combine(root.CreateSubdirectory("covers").FullName, cover);
            var variant = Path.Combine(root.CreateSubdirectory("variants").FullName, AudioVariants.Name(audio));
            foreach (var file in new[] { original, artwork, variant }) await File.WriteAllTextAsync(file, "fixture");
            var song = new Track { Title = "Recoverable", FileFormat = "mp3", AudioFilePath = audio,
                CoverImagePath = cover, UploaderId = owner };
            db.TrackLikes.Add(new TrackLike { Track = song, UserId = listener });
            db.PlaylistTracks.Add(new PlaylistTrack { Track = song, Playlist = new Playlist { OwnerId = listener, Name = "Test" }, Position = 3 });
            db.FolderItems.Add(new FolderItem { Track = song, Folder = new Folder { OwnerId = listener, Name = "Test" } });
            db.Dedications.Add(new Dedication { Track = song, Message = "Fixture", FromName = "QA", ToName = "QA" });
            await db.SaveChangesAsync();
            var id = song.Id;
            db.ChangeTracker.Clear();
            Assert.True(await recovery.MoveAsync(owner, id));
            db.ChangeTracker.Clear();
            var version = (await recovery.Trash(owner).SingleAsync()).OwnerDeletedAt!.Value.Ticks;
            Assert.False(await db.FolderItems.AnyAsync(i => i.TrackId == id));
            Assert.False(await db.Dedications.AnyAsync(i => i.TrackId == id));
            Assert.False(await db.TrackLikes.AnyAsync(i => i.TrackId == id));
            Assert.True(await recovery.RestoreAsync(owner, id, version));
            db.ChangeTracker.Clear();
            Assert.Equal(3, (await db.PlaylistTracks.SingleAsync(i => i.TrackId == id)).Position);
            Assert.True(await db.TrackLikes.AnyAsync(i => i.TrackId == id));
            Assert.True(await db.FolderItems.AnyAsync(i => i.TrackId == id));
            Assert.True(await db.Dedications.AnyAsync(i => i.TrackId == id));
            Assert.Equal(TrackVisibility.Draft, (await db.Tracks.SingleAsync(t => t.Id == id)).Visibility);
            clock.Current = clock.Current.AddDays(1);
            Assert.True(await recovery.MoveAsync(owner, id));
            db.ChangeTracker.Clear();
            var stamp = (await recovery.Trash(owner).SingleAsync()).OwnerDeletedAt!.Value.Ticks;
            clock.Current = clock.Current.AddDays(30).AddTicks(-1);
            Assert.False(await recovery.PermanentlyDeleteAsync(owner, id, stamp, $"DELETE {id}"));
            clock.Current = clock.Current.AddTicks(1);
            Assert.False(await recovery.PermanentlyDeleteAsync(owner, id, version, $"DELETE {id}"));
            Assert.True(await recovery.PermanentlyDeleteAsync(owner, id, stamp, $"DELETE {id}"));
            Assert.False(await db.Tracks.IgnoreQueryFilters().AnyAsync(t => t.Id == id));
            Assert.False(await db.FolderItems.IgnoreQueryFilters().AnyAsync(i => i.TrackId == id));
            Assert.True(await db.Dedications.IgnoreQueryFilters().AnyAsync(i => i.Message == "Fixture" && i.TrackId == null && i.IsHidden));
            Assert.True(File.Exists(original));
            var log = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
            Assert.True(await recovery.CleanAsync(listener, root.FullName, log));
            Assert.True(File.Exists(original));
            // A directory in place of a file simulates a failed filesystem operation.
            File.Delete(original);
            Directory.CreateDirectory(original);
            Assert.False(await recovery.CleanAsync(owner, root.FullName, log));
            Assert.True(await db.TrackMediaRemovals.AnyAsync());
            Directory.Delete(original);
            await File.WriteAllTextAsync(original, "fixture");
            Assert.True(await recovery.CleanAsync(owner, root.FullName, log));
            Assert.False(File.Exists(original));
            Assert.False(File.Exists(variant));
            Assert.False(File.Exists(artwork));
            // Another track, even when hidden, keeps its media.
            await File.WriteAllTextAsync(original, "shared");
            db.Tracks.Add(new Track { Title = "Shared", FileFormat = "mp3", UploaderId = owner,
                AudioFilePath = audio, AdminDeletedAt = DateTime.UtcNow });
            db.TrackMediaRemovals.Add(new TrackMediaRemoval { OwnerId = owner, AudioName = audio });
            await db.SaveChangesAsync();
            Assert.True(await recovery.CleanAsync(owner, root.FullName, log));
            Assert.True(File.Exists(original));
            Assert.Empty(await db.TrackMediaRemovals.ToListAsync());
            db.ChangeTracker.Clear();
        }
        finally { root.Delete(true); }
    }
}

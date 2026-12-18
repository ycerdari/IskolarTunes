using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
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
    public async Task UpgradePreservesExistingNotesAndDeletedNotesCannotEvadeLimitsOrBlockTrackDeletion()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("ISKOLARTUNES_SQL_TEST_CONNECTION")!);
        // Never accept a remote or production database, even when misconfigured.
        Assert.Equal("127.0.0.1,1433", connection.DataSource);
        Assert.Equal("IskolarTunesDedicationsTest", connection.InitialCatalog);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection.ConnectionString).Options;
        await using var db = new ApplicationDbContext(options);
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
        var service = new DedicationService(db, new NotificationService(db));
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
    }
}

using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class AdminConsoleTests
{
    private static ApplicationDbContext Store() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static AdminController Controller(ApplicationDbContext db) => new(db, null!, null!, null!, null!)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
    };

    [Fact]
    public async Task TransfersAndRolesFindAccountsPastBothOldLimits()
    {
        await using var db = Store();
        var role = new IdentityRole(RoleNames.Artist);
        db.Roles.Add(role);
        for (var i = 1; i <= 502; i++)
        {
            db.Users.Add(new ApplicationUser { Id = $"a{i:000}", FullName = $"Account {i:000}" });
            db.Users.Add(new ApplicationUser { Id = $"b{i:000}", FullName = $"Original {i:000}", AdminArchivedAt = DateTime.UtcNow });
        }
        db.Users.Add(new ApplicationUser { Id = "s", FullName = "Suspended 502", AdminSuspendedAt = DateTime.UtcNow });
        db.UserRoles.Add(new IdentityUserRole<string> { RoleId = role.Id, UserId = "a502" });
        await db.SaveChangesAsync();
        var service = new AdminManagementService(db, null!);
        var page = await service.GetUsersAsync(null, status: "active", pageNumber: 26, sourcePage: 34, destinationPage: 34);
        Assert.Equal(new[] { "a501", "a502" }, page.Users.Select(u => u.Id));
        Assert.False(page.HasMore);
        Assert.True(page.Users[1].IsArtist);
        Assert.False(page.MoreSources || page.MoreDestinations);
        Assert.Equal(14, page.TransferAccounts.Count);
        var found = await service.GetUsersAsync(null, role: RoleNames.Artist, sourceSearch: "502", destinationSearch: "502");
        Assert.Equal("a502", Assert.Single(found.Users).Id);
        Assert.Collection(found.TransferAccounts,
            a => Assert.True(a.IsArchived && a.Id == "b502"),
            a => Assert.True(a.IsActive && a.Id == "a502"));
    }

    [Fact]
    public async Task IdenticalUploadTimesPageDeterministicallyAndProtectHeldAndTrashedItems()
    {
        await using var db = Store();
        var time = DateTime.UtcNow;
        for (var i = 1; i <= 64; i++)
            db.Tracks.Add(new Track { Id = i, Title = $"Song {i}", UploaderId = "artist",
                AudioFilePath = "sample.wav", FileFormat = "WAV", UploadedAt = time,
                ActiveTakedownReportId = i == 1 ? 9 : null,
                OwnerDeletedAt = i == 64 ? time : null, AdminDeletedAt = i == 63 ? time : null });
        db.Dedications.Add(new Dedication { Id = 1, FromName = "A", ToName = "B", Message = "Removed", OwnerDeletedAt = time });
        await db.SaveChangesAsync();
        var service = new AdminContentService(db, new NotificationService(db));
        var rows = new List<int>();
        for (var i = 1; i <= 4; i++)
        {
            var page = await service.GetContentAsync("tracks", false, "Song", pageNumber: i);
            Assert.Equal(i != 4, page.HasMore);
            rows.AddRange(page.Items.Select(t => t.Id));
            if (i == 4) Assert.True(page.Items.Last().TakenDown);
        }
        Assert.Equal(Enumerable.Range(1, 62).Reverse(), rows);
        Assert.True((await service.GetContentAsync("tracks", true)).Items.First().IsDeleted);
        Assert.Empty((await service.GetContentAsync("dedications", true)).Items);
        Assert.NotNull(await service.SetDeletedAsync("dedications", 1, true, "admin"));
    }

    [Fact]
    public async Task ArtistQueueFiltersAndPrioritizesSubmissionsBeforePaging()
    {
        await using var db = Store();
        for (var i = 1; i <= 23; i++)
        {
            db.Users.Add(new ApplicationUser
            {
                Id = $"user{i}", FullName = "Applicant", EmailConfirmed = i != 1, College = "CCIS",
                AdminSuspendedAt = i == 2 ? DateTime.UtcNow : null,
                ArtistProfile = new ArtistProfile { StageName = $"Stage {i}", SubmissionId = i == 3 ? null : Guid.NewGuid() }
            });
        }
        await db.SaveChangesAsync();
        var controller = Controller(db);
        async Task<AdminArtistsViewModel> Queue(string? status, int page = 1) =>
            Assert.IsType<AdminArtistsViewModel>(Assert.IsType<ViewResult>(await controller.Artists("CCIS", status, page)).Model);
        Assert.True((await Queue(null)).HasMore);
        Assert.False((await Queue("submitted")).HasMore);
        Assert.Equal(2, (await Queue(null, 2)).Artists.Count);
        Assert.Equal("Stage 1", Assert.Single((await Queue("unconfirmed")).Artists).StageName);
        Assert.Equal("Stage 3", Assert.Single((await Queue("incomplete")).Artists).StageName);
        var dashboard = await new AdminDashboardService(db).GetAsync();
        Assert.Equal(20, dashboard.SubmittedArtists);
        Assert.Equal(22, dashboard.PendingArtists);
        Assert.Equal(7, dashboard.Week.Count);
    }

    [Fact]
    public async Task ReportFilterRetainsDuplicateContextAndSeparatesInquiries()
    {
        await using var db = Store();
        var artist = new ApplicationUser { Id = "owner" };
        var song = new Track { Id = 12, Title = "Night song", Uploader = artist, AudioFilePath = "song.wav", FileFormat = "WAV", ActiveTakedownReportId = 2 };
        db.TakedownReports.AddRange(new TakedownReport { Id = 1, Track = song, Reason = "Check" },
            new TakedownReport { Id = 2, Track = song, Reason = "Reviewed", Status = ModerationReportStatus.ActionTaken },
            new TakedownReport { Id = 3, Reason = "[Privacy inquiry] contact@example.invalid — Request" });
        await db.SaveChangesAsync();
        var controller = Controller(db);
        async Task<AdminReportsViewModel> Cases(string status, string? search = null, string? queue = null) =>
            Assert.IsType<AdminReportsViewModel>(Assert.IsType<ViewResult>(
                await controller.Reports(search: search, status: status, queue: queue)).Model);
        Assert.Equal(1, Assert.Single((await Cases("open", "Night")).TakedownReports).Id);
        Assert.Equal(2, Assert.IsType<Dictionary<int, int>>(controller.ViewData["ReportCounts"])[12]);
        Assert.Equal(2, Assert.Single((await Cases("held")).TakedownReports).Id);
        Assert.Equal(3, Assert.Single((await Cases("open", queue: "inquiries")).TakedownReports).Id);
        Assert.Empty((await Cases("open", queue: "notes")).TakedownReports);
    }

    [Fact]
    public async Task ActivityUsesManilaMidnightAndZeroFillsQuietDays()
    {
        await using var db = Store();
        var today = TimeHelper.ToManila(DateTime.UtcNow).Date;
        var first = today.AddDays(-6).AddHours(-8);
        db.Users.AddRange(new ApplicationUser { Id = "a", CreatedAt = first.AddSeconds(-1) },
            new ApplicationUser { Id = "b", CreatedAt = first },
            new ApplicationUser { Id = "c", CreatedAt = first.AddDays(1).AddSeconds(-1) });
        db.AdminAuditEntries.Add(new AdminAuditEntry { ActorId = "a", TargetType = "Track", TargetId = "1", Action = "Archived" });
        await db.SaveChangesAsync();
        var dashboard = await new AdminDashboardService(db).GetAsync();
        Assert.Equal(3, dashboard.Accounts);
        Assert.Equal(new[] { 2, 0, 0, 0, 0, 0, 0 }, dashboard.Week.Select(d => d.Signups));
        Assert.Equal(1, dashboard.Week.Last().Actions);
        Assert.Equal("Archived", Assert.Single(dashboard.Recent).Action);
    }

    internal static async Task VerifySqlAsync(ApplicationDbContext db, string artistId, int trackId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        db.TakedownReports.Add(new TakedownReport { TrackId = trackId, Reason = "Console SQL check" });
        db.TakedownReports.Add(new TakedownReport { Reason = "[Privacy inquiry] SQL fixture" });
        db.RecordAdmin(artistId, "Fixture", "Track", trackId, "Query check");
        await db.SaveChangesAsync();
        var dashboard = await new AdminDashboardService(db).GetAsync();
        Assert.Contains(dashboard.Week, d => d.Actions > 0);
        Assert.True(dashboard.OpenTrackReports >= 2);
        var users = new AdminManagementService(db, null!);
        var page = await users.GetUsersAsync("Test artist", status: "active", destinationSearch: artistId);
        Assert.Equal(artistId, Assert.Single(page.Users).Id);
        Assert.Contains(page.TransferAccounts, a => a.Id == artistId && a.IsActive);
        var controller = Controller(db);
        var result = Assert.IsType<ViewResult>(await controller.Reports(search: "SQL fixture", status: "open", queue: "inquiries"));
        Assert.Single(Assert.IsType<AdminReportsViewModel>(result.Model).TakedownReports);
        var content = new AdminContentService(db, new NotificationService(db));
        foreach (var kind in new[] { "tracks", "folders", "releases", "playlists", "dedications" })
            await content.GetContentAsync(kind, true, pageNumber: 2);
        await tx.RollbackAsync();
        db.ChangeTracker.Clear();
    }
}

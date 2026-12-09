using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public sealed class AdminDashboardTests
{
    [Fact]
    public async Task PendingApplicationsExcludeSuspendedAndArchivedAccounts()
    {
        await using var db = CreateDb();
        AddApplicant(db, "active", ArtistStatus.Pending);
        var suspended = AddApplicant(db, "suspended", ArtistStatus.Pending);
        suspended.AdminSuspendedAt = DateTime.UtcNow;
        var archived = AddApplicant(db, "archived", ArtistStatus.Pending);
        archived.AdminArchivedAt = DateTime.UtcNow;
        AddApplicant(db, "approved", ArtistStatus.Approved);
        db.Users.Add(new ApplicationUser { Id = "listener", FullName = "Listener" });
        await db.SaveChangesAsync();

        var model = await new AdminDashboardService(db).GetAsync();

        Assert.Equal(5, model.Accounts);
        Assert.Equal(3, model.ActiveAccounts);
        Assert.Equal(1, model.PendingArtists);
    }

    [Fact]
    public async Task TotalsKeepArchivedContentAndItsOpenReportsVisibleToAdmins()
    {
        await using var db = CreateDb();
        var owner = new ApplicationUser
        {
            Id = "archived-owner", FullName = "Archived artist", AdminArchivedAt = DateTime.UtcNow
        };
        db.Users.Add(owner);
        var track = new Track
        {
            Id = 10, Title = "Archived song", UploaderId = owner.Id, Uploader = owner,
            AudioFilePath = "song.mp3", FileFormat = "mp3", AdminDeletedAt = DateTime.UtcNow
        };
        var dedication = new Dedication
        {
            Id = 20, FromName = "Listener", ToName = "Campus", Message = "A song for you",
            AdminDeletedAt = DateTime.UtcNow
        };
        db.Tracks.Add(track);
        db.Dedications.Add(dedication);
        db.TakedownReports.AddRange(
            new TakedownReport { Track = track, Reason = "Open report" },
            new TakedownReport { Track = track, Reason = "Reviewed report", Status = ModerationReportStatus.Dismissed });
        db.DedicationReports.AddRange(
            new DedicationReport { Dedication = dedication, Reason = "Open report" },
            new DedicationReport { Dedication = dedication, Reason = "Reviewed report", Status = ModerationReportStatus.ActionTaken });
        await db.SaveChangesAsync();

        var model = await new AdminDashboardService(db).GetAsync();

        Assert.Equal(1, model.Tracks);
        Assert.Equal(1, model.Dedications);
        Assert.Equal(2, model.ContentItems);
        Assert.Equal(1, model.OpenTrackReports);
        Assert.Equal(1, model.OpenDedicationReports);
        Assert.Equal(2, model.OpenReports);
    }

    private static ApplicationDbContext CreateDb() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static ApplicationUser AddApplicant(ApplicationDbContext db, string id, ArtistStatus status)
    {
        var user = new ApplicationUser { Id = id, FullName = id };
        user.ArtistProfile = new ArtistProfile { UserId = id, User = user, StageName = id, Status = status };
        db.Users.Add(user);
        return user;
    }
}

using IskolarTunes.Data;
using IskolarTunes.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace IskolarTunes.Tests;

public sealed class VisibilityFilterTests
{
    [Fact]
    public void SqlModelBuildsWithoutWarningsOrPendingSchemaChanges()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly")
            .ConfigureWarnings(w => w.Default(WarningBehavior.Throw)).Options;
        using var db = new ApplicationDbContext(options);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    internal static async Task VerifySqlAsync(ApplicationDbContext db)
    {
        await db.Database.MigrateAsync();
        var owner = new ApplicationUser { Id = "owner", PublicFields = ProfileField.None };
        var viewer = new ApplicationUser { Id = "viewer" };
        db.CampusPulseVotes.Add(new CampusPulseVote { User = owner, VibeCode = "chill" });
        db.UserSettings.Add(new UserSetting { User = owner, Key = "expl", Value = "0" });
        db.UserSocialLinks.Add(new UserSocialLink { User = owner, Value = "artist" });
        db.DedicationCapsules.Add(new DedicationCapsule { Owner = owner, Label = "Test", Message = "Hello" });
        db.SessionAuditions.Add(new SessionAudition { Artist = owner, Session = new IskoSession { Title = "Test" } });
        db.CollaborationApplications.Add(new CollaborationApplication
        {
            Applicant = viewer, Request = new CollaborationRequest { Owner = owner }
        });
        db.PlaylistGuests.Add(new PlaylistGuest { Playlist = new Playlist { Name = "Test", Owner = owner }, User = viewer });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var stored = await db.Users.SingleAsync(u => u.Id == owner.Id);
        var applicant = await db.Users.SingleAsync(u => u.Id == viewer.Id);
        Assert.Equal(ProfileField.None, stored.PublicFields);
        Assert.Equal(ProfileField.FullName | ProfileField.College, applicant.PublicFields);

        async Task CheckVisibility(bool visible)
        {
            Assert.Equal(visible, await db.CampusPulseVotes.AnyAsync());
            Assert.Equal(visible, await db.UserSettings.AnyAsync());
            Assert.Equal(visible, await db.UserSocialLinks.AnyAsync());
            Assert.Equal(visible, await db.DedicationCapsules.AnyAsync());
            Assert.Equal(visible, await db.SessionAuditions.AnyAsync());
            Assert.Equal(visible, await db.CollaborationRequests.AnyAsync());
            Assert.Equal(visible, await db.CollaborationApplications.AnyAsync());
            Assert.Equal(visible, await db.PlaylistGuests.AnyAsync());
        }

        await CheckVisibility(true);
        stored.AdminSuspendedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await CheckVisibility(false);
        stored.AdminSuspendedAt = null;
        stored.AdminArchivedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await CheckVisibility(false);
        stored.AdminArchivedAt = null;
        await db.SaveChangesAsync();
        await CheckVisibility(true);

        applicant.AdminSuspendedAt = DateTime.UtcNow;
        var playlist = await db.Playlists.SingleAsync();
        playlist.AdminDeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.True(await db.CollaborationRequests.AnyAsync());
        Assert.False(await db.CollaborationApplications.AnyAsync());
        Assert.False(await db.PlaylistGuests.AnyAsync());
        Assert.True(await db.PlaylistGuests.IgnoreQueryFilters().AnyAsync());
    }
}

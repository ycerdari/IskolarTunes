using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class DedicationOwnerActionsTests
{
    private static (ApplicationDbContext Db, DedicationService Service) Create()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new ApplicationDbContext(options);
        db.Dedications.AddRange(
            new Dedication { Id = 101, FromUserId = "alice", FromName = "Alice",
                ToName = "Blockmates", Message = "Keep going!", Privacy = "Public" },
            new Dedication { Id = 102, FromUserId = "bob", FromName = "Bob",
                ToName = "Friend", Message = "You got this!", Privacy = "Private" });
        db.SaveChanges();
        return (db, new DedicationService(db, new NotificationService(db)));
    }

    [Fact]
    public async Task OnlyOwnerCanDeleteAndDeletionPreservesAuditRecord()
    {
        var (db, service) = Create();
        await using (db)
        {
            var denied = await service.DeleteOwnAsync(101, "bob");
            Assert.False(denied.Ok);
            Assert.Equal(404, denied.StatusCode);

            var own = await service.DeleteOwnAsync(101, "alice");
            Assert.True(own.Ok);

            Assert.Null(await db.Dedications.FirstOrDefaultAsync(d => d.Id == 101));
            var record = await db.Dedications.IgnoreQueryFilters().SingleAsync(d => d.Id == 101);
            Assert.NotNull(record.OwnerDeletedAt);
            Assert.Equal("alice", record.FromUserId);
        }
    }

    [Fact]
    public async Task OnlyOwnerCanArchiveAndRestore()
    {
        var (db, service) = Create();
        await using (db)
        {
            var denied = await service.SetArchiveAsync(102, "alice", true);
            Assert.False(denied.Ok);
            Assert.False((await db.Dedications.SingleAsync(d => d.Id == 102)).IsArchived);

            var archived = await service.SetArchiveAsync(102, "bob", true);
            Assert.True(archived.Ok);
            Assert.True((await db.Dedications.SingleAsync(d => d.Id == 102)).IsArchived);

            var restored = await service.SetArchiveAsync(102, "bob", false);
            Assert.True(restored.Ok);
            Assert.False((await db.Dedications.SingleAsync(d => d.Id == 102)).IsArchived);
        }
    }

    [Fact]
    public async Task PrivateNoteIsReadableOnlyByItsOwner()
    {
        var (db, service) = Create();
        await using (db)
        {
            Assert.Null(await service.GetDetailsAsync(102, "alice"));
            var note = await service.GetDetailsAsync(102, "bob");
            Assert.NotNull(note);
            Assert.True(note!.IsMine);
            Assert.Equal("Friend", note.ToName);
        }
    }

    [Fact]
    public async Task AnonymousNotesRemainManageableByTheirOriginalUser()
    {
        var (db, service) = Create();
        await using (db)
        {
            var note = await db.Dedications.SingleAsync(d => d.Id == 101);
            note.IsAnonymous = true;
            note.FromName = "Anonymous";
            await db.SaveChangesAsync();

            var mine = await service.GetWallAsync("alice", "mine");
            Assert.Single(mine);
            Assert.True(mine[0].IsMine);
            Assert.Equal("Anonymous", mine[0].FromDisplay);
        }
    }
}

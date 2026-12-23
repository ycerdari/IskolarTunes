using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace IskolarTunes.Tests;

public sealed class DedicationIntegrityTests
{
    private static ApplicationDbContext Fixture()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
        var artist = new ApplicationUser { Id = "artist", ArtistProfile = new ArtistProfile
            { StageName = "Campus Band", Status = ArtistStatus.Approved } };
        db.Users.AddRange(new ApplicationUser { Id = "sender", FullName = "Real name" },
            new ApplicationUser { Id = "recipient", FullName = "Sam" },
            new ApplicationUser { Id = "other", FullName = "Sam" });
        db.Tracks.Add(new Track { Id = 1, Uploader = artist, Title = "Track", FileFormat = "mp3", AudioFilePath = "demo.mp3" });
        db.SaveChanges();
        return db;
    }

    [Theory]
    [InlineData("Friends", "SCAＭ")] // Full-width M
    [InlineData("Friends", "ＳＰＡＭ")]
    [InlineData("Friends", "U\u200bLOL")]
    [InlineData("Friends", "putang ina")]
    [InlineData("Friends", "asshole!")]
    [InlineData("example.com", "Hello")]
    [InlineData("\u200b", "Hello")]
    [InlineData("Friends", "https://example.com/")]
    public async Task NewAndEditedNotesApplyTheSameTextChecks(string recipient, string text)
    {
        await using var db = Fixture();
        var service = new DedicationService(db, new NotificationService(db));
        var rejected = await service.CreateAsync("sender", recipient, 1, text, null, true);
        Assert.False(rejected.Ok);
        Assert.Empty(db.Dedications);
        const string original = "Salamat, classmates! 🎵 Our Lady Gaga cover is for you.";
        var good = await service.CreateAsync("sender", "Chicago friends", 1, original, null, true);
        Assert.True(good.Ok);
        var edit = await service.UpdateAsync(good.Id!.Value, "sender", recipient, 1, text, null, true,
            null, null, null, null, "Public");
        Assert.False(edit.Ok);
        Assert.Equal(original, Assert.Single(db.Dedications).Message);
    }

    [Fact]
    public async Task LabelsNeverAddressAccountsAndForgedSignaturesAreIgnored()
    {
        await using var db = Fixture();
        var service = new DedicationService(db, new NotificationService(db));
        var result = await service.CreateAsync("sender", "Sam", 1, "Enjoy", "Forged", false);
        Assert.True(result.Ok);
        Assert.Empty(db.Notifications);
        Assert.Empty(await service.GetWallAsync("recipient", "for-you"));
        Assert.Equal("Real name", Assert.Single(await service.GetWallAsync()).FromDisplay);
        var edited = await service.UpdateAsync(result.Id!.Value, "sender", "Sam", 1, "Good day", "Fake", false,
            null, null, null, null, "Public");
        Assert.True(edited.Ok);
        Assert.Equal("Real name", db.Dedications.Single().FromName);
        db.Users.Single(u => u.Id == "sender").PublicFields = ProfileField.None;
        await db.SaveChangesAsync();
        Assert.Equal("A fellow iskolar", Assert.Single(await service.GetWallAsync()).FromDisplay);
        Assert.Empty(await service.GetWallAsync(search: "Real name"));
    }

    [Fact]
    public async Task MutingSilencesDeliveryAndBlockingRejectsFutureTargeting()
    {
        await using var db = Fixture();
        var service = new DedicationService(db, new NotificationService(db));
        var code = (await service.CodeAsync("recipient")).ToString("N");
        Task<DedicationOperationResult> Send() => service.CreateAsync("sender", "Sam", 1, "A song", "Fake", true, recipientCode: code);
        var sent = await Send();
        Assert.True(sent.Ok);
        var id = sent.Id!.Value;
        Assert.Equal("recipient", Assert.Single(db.Notifications).UserId);
        Assert.Equal("Anonymous", Assert.Single(await service.GetWallAsync("recipient", "for-you")).FromDisplay);
        Assert.Empty(await service.GetWallAsync("other", "for-you"));
        Assert.False(await service.SetControlAsync("sender", id, "block", null));
        Assert.True(await service.SetControlAsync("recipient", id, "mute", null));
        Assert.True((await Send()).Ok);
        Assert.Single(db.Notifications);
        Assert.Empty(await service.GetWallAsync("recipient", "public"));
        Assert.True(await service.SetControlAsync("recipient", id, "block", null));
        Assert.Null(await service.GetDetailsAsync(id, "recipient"));
        Assert.False((await Send()).Ok);
        Assert.NotNull(await service.GetDetailsAsync(id, "other"));
    }

    [Theory]
    [InlineData("Private", "bogus")]
    [InlineData("Unlisted", "bogus")]
    [InlineData("Public", "bogus")]
    [InlineData("unknown", null)]
    public async Task InvalidPrivacyOrDeliveryNeverFallsBackToPublishing(string privacy, string? code)
    {
        await using var db = Fixture();
        var service = new DedicationService(db, new NotificationService(db));
        Assert.False((await service.CreateAsync("sender", "Sam", 1, "A song", null, true, privacy: privacy, recipientCode: code)).Ok);
        Assert.Empty(db.Dedications);
        Assert.Empty(db.Notifications);
    }

    [Fact]
    public async Task PagingAndSearchRespectAvailabilityBeyondOriginalCaps()
    {
        await using var db = Fixture();
        var service = new DedicationService(db, new NotificationService(db));
        for (int i = 2; i <= 80; i++)
        {
            db.Tracks.Add(new Track { Id = i, Title = $"Track {i:D3}", UploaderId = "artist", FileFormat = "mp3",
                AudioFilePath = "test.mp3", IsExplicit = i == 80 });
            db.Dedications.Add(new Dedication { TrackId = 1, ToName = "Sam", FromUserId = "sender",
                FromName = "Sender", Message = "Test", CreatedAt = DateTime.UnixEpoch });
        }
        await db.SaveChangesAsync();
        Assert.Equal(79, Assert.Single(await service.GetComposeOptionsAsync(false, "079")).Id);
        Assert.Empty(await service.GetComposeOptionsAsync(false, "080"));
        Assert.Equal(19, (await service.GetComposeOptionsAsync(false, "Campus Band", 3)).Count);
        var first = await service.GetWallAsync();
        var next = await service.GetWallAsync(offset: 42);
        Assert.Equal(42, first.Count);
        Assert.Equal(37, next.Count);
        Assert.Empty(first.Select(n => n.Id).Intersect(next.Select(n => n.Id)));
    }
}

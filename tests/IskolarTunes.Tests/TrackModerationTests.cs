using System.Security.Claims;
using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IskolarTunes.Tests;

public class TrackModerationTests
{
    private sealed class TestTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static ControllerContext Context(string user) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, user)], "test"))
        }
    };

    private static async Task<AdminController> SeedAsync(ApplicationDbContext db)
    {
        var artist = new ApplicationUser { Id = "artist", ArtistProfile = new ArtistProfile
            { StageName = "Test artist", Status = ArtistStatus.Approved } };
        var song = new Track { Id = 7, Uploader = artist, Title = "Test", AudioFilePath = "test.mp3", FileFormat = "mp3" };
        db.TakedownReports.Add(new TakedownReport { Id = 1, Track = song, Reason = "Private report" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var admin = new AdminController(db, null!, null!, null!, new NotificationService(db))
            { ControllerContext = Context("admin") };
        admin.TempData = new TempDataDictionary(admin.HttpContext, new TestTempData()) { ["init"] = true };
        return admin;
    }

    private static DbContextOptions<ApplicationDbContext> Options() =>
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;

    [Fact]
    public async Task TakedownPreventsPublicationEditingDeletionAndPlaybackUntilRestoredToDraft()
    {
        var options = Options();
        await using var db = new ApplicationDbContext(options);
        var admin = await SeedAsync(db);
        Assert.True(await db.Tracks.PublicTracks().AnyAsync());
        await admin.ResolveReport("track", 1, "take-down", "Rights under review");
        db.ChangeTracker.Clear();
        Assert.False(await db.Tracks.PublicTracks().AnyAsync());
        var decision = await db.TakedownReports.AsNoTracking().SingleAsync();
        Assert.Equal("admin", decision.ResolvedById);
        Assert.NotNull(decision.ResolvedAt);
        var inbox = new NotificationInboxService(db, new FollowService(db, new NotificationService(db)));
        Assert.Equal(1, await inbox.UnreadCountAsync("artist", InboxScope.Studio));
        var notice = await db.Notifications.SingleAsync();
        Assert.Contains("Rights under review", notice.Text);
        Assert.DoesNotContain("Private report", notice.Text);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(db);
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<ApplicationDbContext>();
        await using var provider = services.BuildServiceProvider();
        var studio = new StudioController(db, provider.GetRequiredService<UserManager<ApplicationUser>>(),
            null!, null!, null!, null!, null!, null!, new ConfigurationBuilder().Build(), null!)
            { ControllerContext = Context("artist") };
        Assert.IsType<NotFoundResult>(await studio.ToggleVisibility(7));
        Assert.IsType<NotFoundResult>(await studio.Edit(7));
        Assert.IsType<NotFoundResult>(await studio.Delete(7));
        var media = new MediaController(db, null!, new UserSettingsService(db)) { ControllerContext = Context("artist") };
        Assert.IsType<NotFoundResult>(await media.Audio(7));
        await admin.ResolveReport("track", 1, "take-down", "Duplicate");
        await admin.RestoreTrack(1, " ");
        Assert.False(await db.Tracks.AnyAsync());
        await admin.RestoreTrack(1, "Cleared");
        Assert.Equal(TrackVisibility.Draft, (await db.Tracks.SingleAsync()).Visibility);
        Assert.False(await db.Tracks.PublicTracks().AnyAsync());
        Assert.IsType<NotFoundResult>(await admin.RestoreTrack(1, "Duplicate"));
        Assert.Equal(2, await inbox.UnreadCountAsync("artist", InboxScope.Studio));
        var records = await db.AdminAuditEntries.OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(2, records.Count);
        Assert.Equal("Rights under review", records[0].Reason);
        Assert.Equal("Cleared", records[1].Reason);
        Assert.All(records, e => Assert.Equal("7", e.RelatedId));
    }

    [Fact]
    public async Task StaleArtistWriteCannotOverwriteDecision()
    {
        var options = Options();
        await using var db = new ApplicationDbContext(options);
        var admin = await SeedAsync(db);
        await using var artist = new ApplicationDbContext(options);
        var stale = await artist.Tracks.SingleAsync();
        await admin.ResolveReport("track", 1, "take-down", "Under review");
        stale.Visibility = TrackVisibility.Unlisted;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => artist.SaveChangesAsync());
    }

    [Fact]
    public async Task MissingReasonAndDismissalDoNotRestrictTrack()
    {
        await using var db = new ApplicationDbContext(Options());
        var admin = await SeedAsync(db);
        await admin.ResolveReport("track", 1, "take-down", " ");
        Assert.Equal(ModerationReportStatus.Open, (await db.TakedownReports.SingleAsync()).Status);
        await admin.ResolveReport("track", 1, "dismiss");
        Assert.True(await db.Tracks.PublicTracks().AnyAsync());
        Assert.False(await db.Notifications.AnyAsync());
        Assert.IsType<NotFoundResult>(await admin.RestoreTrack(1, "Not applicable"));
    }

    [Theory]
    [InlineData(RoleNames.Listener, false)]
    [InlineData(RoleNames.Artist, false)]
    [InlineData(RoleNames.Admin, true)]
    public async Task ModerationPolicyRestrictsAccessToAdministrators(string role, bool allowed)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization();
        await using var provider = services.BuildServiceProvider();
        var policy = await AuthorizationPolicy.CombineAsync(provider.GetRequiredService<IAuthorizationPolicyProvider>(),
            typeof(AdminController).GetCustomAttributes(false).OfType<IAuthorizeData>());
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"));
        var result = await provider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(principal, null, policy!);
        Assert.Equal(allowed, result.Succeeded);
    }

    [Fact]
    public void AdminActionsRequireRoleAndAntiforgery()
    {
        var controller = typeof(AdminController);
        Assert.Contains(controller.GetCustomAttributes(false).OfType<AuthorizeAttribute>(), a => a.Roles == RoleNames.Admin);
        foreach (var action in new[] { nameof(AdminController.ResolveReport), nameof(AdminController.RestoreTrack) })
        {
            var attributes = controller.GetMethod(action)!.GetCustomAttributes(false);
            Assert.Contains(attributes, a => a is HttpPostAttribute);
            Assert.Contains(attributes, a => a is ValidateAntiForgeryTokenAttribute);
            Assert.DoesNotContain(attributes, a => a is AllowAnonymousAttribute);
        }
    }

    [Fact]
    public async Task AuditSearchFiltersBeforePagingAndOrdersNewestFirst()
    {
        await using var db = new ApplicationDbContext(Options());
        var admin = await SeedAsync(db);
        for (int i = 0; i < 42; i++) db.RecordAdmin("mod", "Content archived", "tracks", i, "Matched");
        db.RecordAdmin("other", "Artist approved", "Artist profile", 1);
        await db.SaveChangesAsync();
        var page = Assert.IsType<ViewResult>(await admin.Audit(" Matched ", 2));
        var items = Assert.IsType<List<AdminAuditEntry>>(page.Model);
        Assert.Equal(new[] { "1", "0" }, items.Select(e => e.TargetId));
        Assert.IsType<BadRequestResult>(await admin.Audit(new string('a', 301)));
    }

    [Fact]
    public async Task BlankActorCannotCreateDecisionOrHistory()
    {
        await using var db = new ApplicationDbContext(Options());
        var admin = await SeedAsync(db);
        admin.ControllerContext = Context("");
        Assert.IsType<ForbidResult>(await admin.ResolveReport("track", 1, "dismiss"));
        Assert.Empty(await db.AdminAuditEntries.ToListAsync());
        Assert.Equal(ModerationReportStatus.Open, (await db.TakedownReports.SingleAsync()).Status);
    }

    [Fact]
    public void SqlServerModelAndMigrationAgree()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=127.0.0.1;Database=ScriptOnly;Integrated Security=true").Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript("20261217230300_AddDedicationScrapbook");
        Assert.Contains("ActiveTakedownReportId", sql);
        Assert.Contains("WHERE Status = 1", sql);
        Assert.Contains("ActiveTakedownReportId", db.Tracks.PublicTracks().ToQueryString());
    }
}

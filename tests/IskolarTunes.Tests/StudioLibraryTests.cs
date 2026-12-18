using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class StudioLibraryTests
{
    private static ApplicationDbContext Store() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static readonly DateTime Now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
    private static ApplicationUser Artist(string id) => new()
    {
        Id = id, ArtistProfile = new ArtistProfile { Status = ArtistStatus.Approved, StageName = id }
    };
    private static Track Song(ApplicationUser owner, string name) =>
        new() { Title = name, Uploader = owner, AudioFilePath = "sample.wav", FileFormat = "WAV", UploadedAt = Now };

    [Fact]
    public async Task TrendsUseManilaMidnightAndCountDistinctListenersAcrossTracks()
    {
        await using var db = Store();
        var artist = Artist("artist");
        var other = Artist("other");
        var first = Song(artist, "First");
        var second = Song(artist, "Second");
        var hidden = Song(artist, "Hidden");
        hidden.ActiveTakedownReportId = 8;
        first.PlayCount = 15;
        second.PlayCount = 7;
        var start = new DateTime(2026, 12, 11, 16, 0, 0, DateTimeKind.Utc);
        void Listen(Track track, string user, DateTime date) =>
            db.TrackPlays.Add(new TrackPlay { Track = track, UserId = user, PlayedAt = date });
        Listen(first, "a", start.AddSeconds(-1));
        Listen(first, "a", start);
        Listen(first, "a", start.AddMinutes(10));
        Listen(first, "b", Now);
        Listen(second, "b", Now.AddHours(-1));
        Listen(second, "future", Now.AddSeconds(1));
        Listen(hidden, "hidden", Now);
        Listen(Song(other, "Elsewhere"), "other", Now);
        db.TrackLikes.AddRange(new TrackLike { Track = first, UserId = "a" }, new TrackLike { Track = hidden, UserId = "b" });
        db.Notifications.AddRange(
            new Notification { User = artist, Type = NotificationType.TrackModeration, Text = "Decision" },
            new Notification { User = artist, Type = NotificationType.TrackModeration, Text = "Deleted", IsDeleted = true },
            new Notification { User = other, Type = NotificationType.TrackModeration, Text = "Private" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new StudioLibrary(db, artist.Id);
        var week = await service.DashboardAsync("Artist", 7, Now);
        Assert.Equal(2, week.TrackCount);
        Assert.Equal(2, week.PublicTrackCount);
        Assert.Equal(22, week.TotalPlays);
        Assert.Equal(1, week.TotalLikes);
        Assert.Equal(2, week.UniqueListeners);
        Assert.Equal(new long[] { 2, 0, 0, 0, 0, 0, 2 }, week.Days.Select(d => d.Plays));
        Assert.Equal(new StudioHit(first.Id, first.Title, 3, 2), week.TopTracks[0]);
        Assert.Equal("Decision", week.ModerationNotice);
        Assert.Equal(5, week.RecentActivity.Count);
        Assert.DoesNotContain(week.RecentActivity, x => x.PlayedAt > Now || x.TrackTitle == "Hidden");
        var month = await service.DashboardAsync("Artist", 28, Now);
        Assert.Equal(28, month.Days.Count);
        Assert.Equal(5, month.Days.Sum(d => d.Plays));
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task CatalogPagesThroughTiedUploadsAndSearchesBeyondSixty()
    {
        await using var db = Store();
        var artist = Artist("artist");
        var rare = Song(artist, "Deep cut");
        rare.Visibility = TrackVisibility.Unlisted;
        rare.FeaturedArtists = "Vocalist";
        rare.Release = new Release { Owner = artist, Title = "Travel" };
        rare.Genre = "Folk";
        rare.PlayCount = 42;
        db.TrackLikes.Add(new TrackLike { UserId = "fan", Track = rare });
        await db.SaveChangesAsync();
        for (int i = 0; i < 62; i++) db.Tracks.Add(Song(artist, "Same"));
        db.Tracks.Add(Song(Artist("other"), "Deep cut"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new StudioLibrary(db, artist.Id);
        var ids = new HashSet<int>();
        for (int page = 1; page <= 4; page++)
        {
            var result = await service.CatalogAsync(null, null, null, page);
            Assert.Equal(63, result.Total);
            Assert.Equal(page == 4 ? 3 : 20, result.Items.Count);
            Assert.All(result.Items, r => Assert.True(ids.Add(r.Id)));
        }
        Assert.Contains(rare.Id, ids);
        foreach (var term in new[] { "Deep", "Folk", "Travel", "Vocalist" })
            Assert.Equal(rare.Id, Assert.Single((await service.CatalogAsync(term, "Unlisted", "title", 1)).Items).Id);
        Assert.Empty((await service.CatalogAsync("Deep", "Public", null, 1)).Items);
        foreach (var sort in new[] { "likes", "plays" })
            Assert.Equal(rare.Id, (await service.CatalogAsync("", null, sort, 1)).Items[0].Id);
        Assert.Equal(4, (await service.CatalogAsync(null, null, null, int.MaxValue)).Page);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task DecisionsAreReadOnlyAndExcludeOtherOwnersArchivesAndTrash()
    {
        await using var db = Store();
        var artist = Artist("artist");
        var locked = Song(artist, "Limited");
        var deleted = Song(artist, "Trash");
        deleted.OwnerDeletedAt = Now;
        var archived = Song(artist, "Archived");
        archived.AdminDeletedAt = Now;
        foreach (var track in new[] { locked, deleted, archived, Song(Artist("other"), "Another") })
        {
            var report = new TakedownReport { Track = track, Reason = "Private", DecisionNote = "Public decision" };
            db.TakedownReports.Add(report);
            track.ActiveTakedownReportId = report.Id;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new StudioLibrary(db, artist.Id);
        Assert.Empty((await service.CatalogAsync(null, null, null, 1)).Items);
        var result = await service.CatalogAsync(null, "TakenDown", null, 1);
        Assert.Empty(result.Items);
        Assert.Equal(new StudioDecision("Limited", "Public decision"), Assert.Single(result.Decisions));
        Assert.Empty(db.ChangeTracker.Entries());
    }

    internal static async Task VerifySqlAsync(ApplicationDbContext db, string owner, string listener, int id)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        db.TrackPlays.Add(new TrackPlay { UserId = listener, TrackId = id, PlayedAt = Now });
        await db.SaveChangesAsync();
        var service = new StudioLibrary(db, owner);
        var dashboard = await service.DashboardAsync("Test artist", 7, Now);
        Assert.Equal(1, dashboard.UniqueListeners);
        Assert.Equal(1, dashboard.Days[^1].Plays);
        Assert.Equal(id, Assert.Single(dashboard.TopTracks).Id);
        Assert.Equal(id, Assert.Single((await service.CatalogAsync("Test song", "Public", "likes", 1)).Items).Id);
        var report = new TakedownReport { TrackId = id, Reason = "Report", DecisionNote = "Notice" };
        db.TakedownReports.Add(report);
        await db.SaveChangesAsync();
        await db.Tracks.Where(t => t.Id == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.ActiveTakedownReportId, report.Id));
        Assert.Equal("Notice", Assert.Single((await service.CatalogAsync(null, "TakenDown", null, 1)).Decisions).Note);
        Assert.Empty((await service.DashboardAsync("Test artist", 7, Now)).TopTracks);
        await tx.RollbackAsync();
        db.ChangeTracker.Clear();
    }
}

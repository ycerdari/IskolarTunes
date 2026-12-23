using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class DatabaseOptimizationTests
{
    private static ApplicationDbContext Store() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task PreferenceCopiesAreIsolatedAndWritesInvalidateCachedValues()
    {
        await using var db = Store();
        db.Users.AddRange(new ApplicationUser { Id = "a" }, new ApplicationUser { Id = "b" });
        await db.SaveChangesAsync();
        var settings = new UserSettingsService(db);
        Assert.True(await settings.SetAsync("a", "expl", "0"));
        (await settings.GetAllAsync("a"))["expl"] = "1";
        Assert.False(await settings.AllowsExplicitAsync("a"));
        Assert.True(await settings.AllowsExplicitAsync("b"));
        Assert.True(await settings.SetAsync("a", "expl", "1"));
        Assert.Equal("1", (await settings.GetAllAsync("a"))["expl"]);
    }

    [Fact]
    public async Task DisplayKeepsLegacyGenreAndViewerLikesWithoutTrackingEntities()
    {
        await using var db = Store();
        var artist = new ApplicationUser { Id = "artist", ArtistProfile = new ArtistProfile
            { StageName = "Band", Status = ArtistStatus.Approved } };
        var song = new Track { Uploader = artist, Title = "Song", Genre = "Pop", AudioFilePath = "a", FileFormat = "wav" };
        db.Tracks.Add(song);
        db.TrackLikes.AddRange(new TrackLike { Track = song, UserId = "a" }, new TrackLike { Track = song, UserId = "b" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var query = db.Tracks.PublicTracks().InGenre("Pop");
        var result = await query.ForDisplay("a", details: true).SingleAsync();
        Assert.Equal(2, result.LikeCount);
        Assert.True(result.LikedByMe);
        Assert.False((await query.ForDisplay("c", details: true).SingleAsync()).LikedByMe);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public void DisplaySqlDoesNotSelectCredentialsAudioOrIndividualLikes()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=TranslationOnly").Options);
        var sql = db.Tracks.PublicTracks().ForDisplay("a", details: true).ToQueryString();
        Assert.Contains("COUNT(", sql);
        Assert.Contains("EXISTS", sql);
        Assert.DoesNotContain("PasswordHash", sql);
        Assert.DoesNotContain("AudioFilePath", sql);
        Assert.DoesNotContain("LikedAt", sql);
    }

    [Fact]
    public async Task MixedPagesIncludePinnedLikesExactlyOnce()
    {
        await using var db = Store();
        db.Users.Add(new ApplicationUser { Id = "viewer" });
        await db.SaveChangesAsync();
        await VerifyPagesAsync(db, "viewer");
    }

    private static async Task VerifyPagesAsync(ApplicationDbContext db, string viewer)
    {
        var settings = new UserSettingsService(db);
        Assert.True(await settings.SetAsync(viewer, "favfirst", "1"));
        for (var i = 0; i < 65; i++)
            db.Playlists.Add(new Playlist { OwnerId = viewer, Name = $"A{i:00}" });
        await db.SaveChangesAsync();
        var library = new LibraryService(db, settings);
        var first = await library.GetItemsAsync(viewer, "all", "alphabetical", null, null);
        var second = await library.GetItemsAsync(viewer, "all", "alphabetical", null, null, 2);
        Assert.Equal("Liked songs", first.Items.First().Name);
        Assert.True(first.HasMore);
        Assert.False(second.HasMore);
        Assert.Equal(6, second.Items.Count);
        Assert.Equal(66, first.Items.Concat(second.Items).Select(i => i.Name).Distinct().Count());
    }

    internal static async Task VerifySqlReadsAsync(ApplicationDbContext db, string viewer, int trackId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        for (var i = 0; i < 50; i++)
        {
            var user = new ApplicationUser { Id = $"benchmark-{i}" };
            db.Users.Add(user);
            db.TrackLikes.Add(new TrackLike { UserId = user.Id, TrackId = trackId });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var connection = (SqlConnection)db.Database.GetDbConnection();
        connection.StatisticsEnabled = true;
        var query = db.Tracks.PublicTracks().Where(t => t.Id == trackId);
        connection.ResetStatistics();
        var original = await query.Include(t => t.Uploader!).ThenInclude(u => u.ArtistProfile)
            .Include(t => t.Likes).SingleAsync();
        var before = (long)connection.RetrieveStatistics()["BytesReceived"]!;
        db.ChangeTracker.Clear();
        connection.ResetStatistics();
        var result = await query.ForDisplay(viewer, details: true).SingleAsync();
        var after = (long)connection.RetrieveStatistics()["BytesReceived"]!;
        foreach (var college in Colleges.Filters)
        {
            db.Tracks.Add(new Track { Title = college, College = college, UploaderId = original.UploaderId,
                AudioFilePath = "fixture.wav", FileFormat = "wav" });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        connection.ResetStatistics();
        var suggestions = await MusicPassport.Suggestions(db, viewer, false).ToListAsync();
        Assert.Equal(1L, (long)connection.RetrieveStatistics()["ServerRoundtrips"]!);
        Assert.Equal(Colleges.Filters.Order(), suggestions.Select(s => s.College).Order());
        connection.StatisticsEnabled = false;
        Assert.Equal(original.Likes.Count, result.LikeCount);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.True(after < before, $"Expected a smaller SQL response. Before {before}, after {after} bytes.");
        await VerifyPagesAsync(db, viewer);
        await tx.RollbackAsync();
        db.ChangeTracker.Clear();
    }
}

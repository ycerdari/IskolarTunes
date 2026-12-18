using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Controllers;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public sealed class FollowServiceTests
{
    [Fact]
    public async Task FollowingIsIdempotentAndIndependentFromArtistBookmarks()
    {
        await using var db = await OpenAsync();
        var service = new FollowService(db, new NotificationService(db));
        Assert.True((await service.SetAsync("listener", 7, true)).Following);
        Assert.True((await service.SetAsync("listener", 7, true)).Ok);
        Assert.Single(await service.Following("listener").ToListAsync());
        db.LibrarySavedArtists.Add(new LibrarySavedArtist { UserId = "listener", ArtistProfileId = 7 });
        await db.SaveChangesAsync();

        var library = new LibraryService(db, new UserSettingsService(db));
        var item = Assert.Single((await library.GetItemsAsync("listener", "artists", "recents", null, null)).Items);
        Assert.True(item.IsSavedArtist && item.IsFollowedArtist);

        Assert.True((await service.SetAsync("listener", 7, false)).Ok);
        Assert.True((await service.SetAsync("listener", 7, false)).Ok);
        Assert.Empty(await service.Following("listener").ToListAsync());
        item = Assert.Single((await library.GetItemsAsync("listener", "artists", "recents", null, null)).Items);
        Assert.True(item.IsSavedArtist);
        Assert.False(item.IsFollowedArtist);
    }

    [Fact]
    public async Task RejectsSelfFollowAndDisabledArtistRequests()
    {
        await using var db = await OpenAsync();
        var service = new FollowService(db, new NotificationService(db));
        Assert.False((await service.SetAsync("artist", 7, true)).Ok);
        await new UserSettingsService(db).SetAsync("artist", "allowfollows", "0");
        Assert.False(await service.AllowsFollowsAsync("artist"));
        Assert.False((await service.SetAsync("listener", 7, true)).Ok);
        Assert.Empty(await db.Follows.ToListAsync());
    }

    [Fact]
    public async Task HiddenUsersAndUnapprovedArtistsAreExcluded()
    {
        await using var db = await OpenAsync();
        var service = new FollowService(db, new NotificationService(db));
        Assert.True((await service.SetAsync("listener", 7, true)).Ok);
        var listener = await db.Users.SingleAsync(user => user.Id == "listener");
        listener.AdminSuspendedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.Empty(await db.Follows.ToListAsync());
        listener.AdminSuspendedAt = null;
        var artist = await db.ArtistProfiles.SingleAsync();
        artist.Status = ArtistStatus.Pending;
        await db.SaveChangesAsync();
        Assert.Empty(await service.Following("listener").ToListAsync());
        Assert.True((await service.SetAsync("listener", 7, true)).Missing);
    }

    [Fact]
    public async Task LibraryIncludesFollowedOnlyArtistsAndRespectsPrivateCollegeInSearch()
    {
        await using var db = await OpenAsync();
        var settings = new UserSettingsService(db);
        var library = new LibraryService(db, settings);
        Assert.True((await new FollowService(db, new NotificationService(db)).SetAsync("listener", 7, true)).Ok);
        var artist = await db.Users.SingleAsync(user => user.Id == "artist");
        artist.College = "CCIS";
        await db.SaveChangesAsync();
        var matching = await library.GetItemsAsync("listener", "artists", "creator", null, "CCIS");
        var item = Assert.Single(matching.Items);
        Assert.True(item.IsFollowedArtist);
        Assert.False(item.IsSavedArtist);
        await settings.SetAsync("artist", "vis", "1");
        Assert.Empty((await library.GetItemsAsync("listener", "artists", "creator", null, "CCIS")).Items);
        Assert.Equal("", Assert.Single((await library.GetItemsAsync("listener", "artists", "creator", null, null)).Items).Creator);
    }

    [Fact]
    public async Task ArtistTracksPageIncludesOlderSongsAndClampsInvalidPageNumbers()
    {
        await using var db = await OpenAsync();
        var timestamp = DateTime.UtcNow;
        for (var id = 1; id <= 62; id++)
        {
            db.Tracks.Add(new Track { Id = id, UploaderId = "artist", Title = $"Song {id}", UploadedAt = timestamp,
                Visibility = id == 62 ? TrackVisibility.Draft : TrackVisibility.Public });
        }
        await db.SaveChangesAsync();
        var controller = new ArtistsController(db, new FollowService(db, new NotificationService(db)), new ProfileService(db, null!), null!, null!, null!, new UserSettingsService(db))
        {
            ControllerContext = new ControllerContext { HttpContext = ListenerContext() }
        };

        var first = Assert.IsType<ArtistViewModel>(Assert.IsType<ViewResult>(await controller.Details("artist", -1)).Model);
        var last = Assert.IsType<ArtistViewModel>(Assert.IsType<ViewResult>(await controller.Details("artist", int.MaxValue)).Model);
        Assert.Equal(1, first.TrackPage);
        Assert.Equal(2, last.TrackPage);
        Assert.Equal(2, last.LastTrackPage);
        Assert.Equal(61, last.TrackCount);
        Assert.Equal(Enumerable.Range(1, 60), first.Tracks.Select(track => track.Id));
        Assert.Equal(61, Assert.Single(last.Tracks).Id);
    }

    [Fact]
    public async Task ArtistAlbumArtComesOnlyFromVisibleTracksEvenWhenADraftHasTheFirstCover()
    {
        await using var db = await OpenAsync();
        db.Releases.Add(new Release { Id = 9, OwnerId = "artist", Title = "After class", Year = 2026, ReleaseType = ReleaseType.EP });
        db.Tracks.AddRange(
            new Track { Id = 1, ReleaseId = 9, UploaderId = "artist", Title = "Draft", Visibility = TrackVisibility.Draft, CoverImagePath = "draft.jpg" },
            new Track { Id = 2, ReleaseId = 9, UploaderId = "artist", Title = "No art" },
            new Track { Id = 3, ReleaseId = 9, UploaderId = "artist", Title = "Public", CoverImagePath = "visible.jpg" });
        await db.SaveChangesAsync();
        var controller = new ArtistsController(db, new FollowService(db, new NotificationService(db)), new ProfileService(db, null!), null!, null!, null!, new UserSettingsService(db))
        {
            ControllerContext = new ControllerContext { HttpContext = ListenerContext() }
        };

        var result = Assert.IsType<ViewResult>(await controller.Details("artist"));
        var album = Assert.Single(Assert.IsType<ArtistViewModel>(result.Model).Albums);
        Assert.Equal(2026, album.Year);
        Assert.Equal(ReleaseType.EP, album.ReleaseType);
        Assert.Equal(3, album.CoverTrackId);

        (await db.Tracks.SingleAsync(track => track.Id == 3)).CoverImagePath = null;
        await db.SaveChangesAsync();
        result = Assert.IsType<ViewResult>(await controller.Details("artist"));
        Assert.Null(Assert.Single(Assert.IsType<ArtistViewModel>(result.Model).Albums).CoverTrackId);
    }

    private static DefaultHttpContext ListenerContext() => new()
    {
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "listener")], "test"))
    };

    private static async Task<ApplicationDbContext> OpenAsync()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var artist = new ApplicationUser { Id = "artist", FullName = "Artist" };
        db.Users.AddRange(artist, new ApplicationUser { Id = "listener", FullName = "Listener" });
        db.ArtistProfiles.Add(new ArtistProfile { Id = 7, User = artist, UserId = artist.Id,
            StageName = "Stage Name", Status = ArtistStatus.Approved });
        await db.SaveChangesAsync();
        return db;
    }
}

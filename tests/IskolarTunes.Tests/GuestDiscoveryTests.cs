using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace IskolarTunes.Tests;

public sealed class GuestDiscoveryTests
{
    private sealed class TestEnvironment(string root) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "IskolarTunes.Tests";
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = root;
        public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static ApplicationDbContext Open() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Track Song(int id)
    {
        var artist = new ApplicationUser { Id = $"artist-{id}" };
        artist.ArtistProfile = new ArtistProfile { User = artist, StageName = $"Band {id}", Status = ArtistStatus.Approved };
        return new Track { Id = id, Title = $"Song {id}", Uploader = artist, RightsConfirmed = true,
            AudioFilePath = "demo-morning-signal.wav", FileFormat = "WAV", DurationSeconds = 8,
            UploadedAt = DateTime.UnixEpoch };
    }

    [Fact]
    public async Task OnlyApprovedPublicCleanRightsConfirmedSongsAreDiscoverable()
    {
        await using var db = Open();
        var rows = Enumerable.Range(1, 11).Select(Song).ToArray();
        rows[1].IsExplicit = true;
        rows[2].Visibility = TrackVisibility.Draft;
        rows[3].Visibility = TrackVisibility.Unlisted;
        rows[4].ActiveTakedownReportId = 10;
        rows[5].AdminDeletedAt = DateTime.UtcNow;
        rows[6].OwnerDeletedAt = DateTime.UtcNow;
        rows[7].Uploader!.ArtistProfile!.Status = ArtistStatus.Pending;
        rows[8].Uploader!.AdminSuspendedAt = DateTime.UtcNow;
        rows[9].Uploader!.AdminArchivedAt = DateTime.UtcNow;
        rows[10].RightsConfirmed = false;
        db.Tracks.AddRange(rows);
        await db.SaveChangesAsync();
        Assert.Equal(1, (await GuestDiscovery.Eligible(db).SingleAsync()).Id);
        var media = new MediaController(db, new TestEnvironment("."), new UserSettingsService(db))
        { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        var clip = Assert.IsType<FileContentResult>(await media.Preview(1, default));
        Assert.Equal(44 + 4 * 22050 * 2, clip.FileContents.Length);
        Assert.False(clip.EnableRangeProcessing);
        foreach (var row in rows.Skip(1))
        {
            Assert.IsType<NotFoundResult>(await media.Preview(row.Id, default));
            Assert.IsType<NotFoundResult>(await media.Cover(row.Id));
        }
        rows[0].ActiveTakedownReportId = 12;
        await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await media.Preview(1, default));
    }

    [Fact]
    public async Task GuestPagesHaveStablePagingAndArtistSearch()
    {
        await using var db = Open();
        db.Tracks.AddRange(Enumerable.Range(1, 13).Select(Song));
        await db.SaveChangesAsync();
        using var services = GuestServices(new TestEnvironment("."));
        var controller = GuestHome(db, services);
        Assert.Equal(6, Page(await controller.Index(null, null)).Songs.Count);
        var first = Page(await GuestDiscovery.Show(controller, db, "Tracks"));
        Assert.True(first.More);
        Assert.Equal(12, first.Songs.Count);
        Assert.Equal(1, Assert.Single(Page(await GuestDiscovery.Show(controller, db, "Tracks", 2)).Songs).Id);
        Assert.Equal(13, Assert.Single(Page(await GuestDiscovery.Show(controller, db, "Search", query: "Band 13")).Songs).Id);
        Assert.IsType<NotFoundResult>(await GuestDiscovery.Show(controller, db, "Track", track: 100));
        Assert.IsType<BadRequestResult>(await GuestDiscovery.Show(controller, db, "Tracks", 0));
    }

    [Fact]
    public async Task ArtistClipsAreOptInBoundedAndInvalidatedByReplacement()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var env = new TestEnvironment(root.FullName);
            var key = Guid.NewGuid().ToString("N");
            var name = key + ".mp3";
            Assert.False(GuestClips.Available(env, name, 60));
            Assert.Null(await GuestClips.ReadAsync(env, name, 60, default));
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "PrivateUploads", "guest-previews"));
            await File.WriteAllBytesAsync(Path.Combine(folder.FullName, key + ".pcm"), new byte[1102500]);
            Assert.True(GuestClips.Available(env, name, 60));
            Assert.Equal(44 + 20 * 44100, (await GuestClips.ReadAsync(env, name, 60, default))!.Length);
            Assert.Equal(44 + 5 * 44100, (await GuestClips.ReadAsync(env, name, 10, default))!.Length);
            Assert.Null(await GuestClips.ReadAsync(env, name, 5, default));
            Assert.Null(await GuestClips.ReadAsync(env, Guid.NewGuid().ToString("N") + ".mp3", 60, default));
        }
        finally { root.Delete(true); }
    }

    private static ServiceProvider GuestServices(IWebHostEnvironment env)
    {
        var services = new ServiceCollection().AddSingleton(env);
        services.AddLogging();
        services.AddControllersWithViews();
        return services.BuildServiceProvider();
    }

    private static HomeController GuestHome(ApplicationDbContext db, ServiceProvider services) =>
        new(db, new UserSettingsService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services }
            }
        };

    private static GuestPage Page(IActionResult result) =>
        Assert.IsType<GuestPage>(Assert.IsType<ViewResult>(result).Model);

    [Fact]
    public async Task EmptySamplerIsReadOnlyAndGivesWayToTheFirstEligibleRecording()
    {
        await using var db = Open();
        using var services = GuestServices(new TestEnvironment("."));
        var home = GuestHome(db, services);
        var empty = Page(await home.Index(null, null));
        Assert.True(empty.IsSampler);
        Assert.Equal(6, empty.Songs.Count);
        Assert.Equal(6, empty.Artists.Count);
        Assert.Equal("Quiet Current", empty.Songs[0].Title);
        Assert.Equal("Tala", Assert.Single(Page(await home.Index("COC", null)).Artists).Name);
        Assert.Empty(db.ChangeTracker.Entries());
        var track = Song(1);
        track.AudioFilePath = Guid.NewGuid().ToString("N") + ".mp3";
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        var live = Page(await home.Index(null, null));
        Assert.False(live.IsSampler);
        Assert.Null(Assert.Single(live.Songs).Sample);
        Assert.False(live.Songs[0].Preview);
        Assert.Equal("Band 1", Assert.Single(live.Artists).Name);
        var unmatched = Page(await home.Index("CE", null));
        Assert.False(unmatched.IsSampler);
        Assert.Empty(unmatched.Songs);
        Assert.Empty(unmatched.Artists);
    }

    [Fact]
    public async Task DiscoveryRanksWeeklyPlaysAndMatchesDistinctArtistsAndCollegesAcrossPages()
    {
        await using var db = Open();
        using var services = GuestServices(new TestEnvironment("."));
        var home = GuestHome(db, services);
        var songs = Enumerable.Range(1, 16).Select(Song).ToArray();
        foreach (var song in songs) song.College = song.Id == 2 ? "CAL" : "CCIS";
        songs[0].Plays.Add(new TrackPlay { PlayedAt = DateTime.UtcNow, UserId = "fan" });
        songs[1].Plays.Add(new TrackPlay { PlayedAt = DateTime.UtcNow.AddDays(-9), UserId = "fan" });
        songs[14].Uploader = songs[13].Uploader;
        songs[15].College = "CE";
        songs[15].IsExplicit = true;
        db.Tracks.AddRange(songs);
        await db.SaveChangesAsync();
        var live = Page(await home.Index(null, null));
        Assert.Equal(1, live.Songs.First().Id);
        Assert.DoesNotContain(live.Songs, s => s.Id == 2);
        Assert.Equal(new[] { "CCIS", "CAL" }, live.Colleges);
        Assert.Equal(6, live.Artists.Select(a => a.Id).Distinct().Count());
        var cal = Page(await home.Index("CAL", null));
        Assert.Equal(2, Assert.Single(cal.Songs).Id);
        Assert.Equal("Band 2", Assert.Single(cal.Artists).Name);
        var artists = Page(await GuestDiscovery.Show(home, db, "Artists", 2, browse: true, artistsOnly: true));
        Assert.Equal(2, artists.Artists.Count);
        Assert.Empty(artists.Songs);
        Assert.False(artists.More);
    }

    [Fact]
    public async Task PublicPortraitRequiresAnEligibleRecordingAndIsRevokedWithIt()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var env = new TestEnvironment(dir.FullName);
            var photos = Directory.CreateDirectory(Path.Combine(dir.FullName, "PrivateUploads", "profile-photos"));
            await File.WriteAllBytesAsync(Path.Combine(photos.FullName, "profile.png"), [1, 2, 3]);
            await using var db = Open();
            var row = Song(1);
            row.Uploader!.ArtistProfile!.ProfilePhotoPath = "profile.png";
            db.Tracks.Add(row);
            await db.SaveChangesAsync();
            var media = new MediaController(db, env, new UserSettingsService(db))
            { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
            Assert.IsType<PhysicalFileResult>(await media.GuestArtistPhoto(row.UploaderId, default));
            Assert.Contains("no-store", media.Response.Headers.CacheControl.ToString());
            row.ActiveTakedownReportId = 7;
            await db.SaveChangesAsync();
            Assert.IsType<NotFoundResult>(await media.GuestArtistPhoto(row.UploaderId, default));
        }
        finally { dir.Delete(true); }
    }
}

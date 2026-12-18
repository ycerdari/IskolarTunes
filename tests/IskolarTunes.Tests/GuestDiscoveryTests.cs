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
        var registrations = new ServiceCollection().AddSingleton<IWebHostEnvironment>(new TestEnvironment("."));
        registrations.AddLogging();
        registrations.AddControllersWithViews();
        using var services = registrations.BuildServiceProvider();
        var controller = new HomeController(db, new UserSettingsService(db))
        { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } } };
        static GuestPage Page(IActionResult result) => Assert.IsType<GuestPage>(Assert.IsType<ViewResult>(result).Model);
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
}

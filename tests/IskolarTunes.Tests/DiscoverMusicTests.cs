using System.Security.Claims;
using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class DiscoverMusicTests
{
    [Fact]
    public async Task CollegeFiltersOnlyItsOwnCatalogueBeforeTakingTheNewestReleases()
    {
        await using var db = Database();
        var artist = Artist();
        var ep = new Release { Title = "Early EP", ReleaseType = ReleaseType.EP, Owner = artist };
        var opening = Song(artist, "Opening", ep);
        var closing = Song(artist, "Closing", ep);
        closing.CoverImagePath = "cover.jpg";
        db.Tracks.AddRange(opening, closing);
        for (int i = 0; i < 12; i++)
            db.Tracks.Add(new Track { Title = $"Song {i}", College = "CAL", Genre = "Pop", Uploader = artist,
                UploadedAt = DateTime.UtcNow.AddMinutes(i + 1), AudioFilePath = "song.wav" });
        await db.SaveChangesAsync();

        var all = await Home(db);
        var ccis = await Home(db, "CCIS");
        Assert.Equal(10, all.CollegeCatalogue.Count);
        Assert.Equal("New from PUP artists", ccis.ShelfTitle);
        Assert.Equal(all.Shelf.Select(t => t.Id), ccis.Shelf.Select(t => t.Id));
        Assert.Equal(all.NewSingles.Select(c => c.Id), ccis.NewSingles.Select(c => c.Id));
        var card = Assert.Single(ccis.CollegeCatalogue);
        Assert.Equal(ep.Id, card.Id);
        Assert.Equal(2, card.SongCount);
        Assert.Equal(closing.Id, card.CoverTrackId);
        Assert.Single(ccis.NewAlbums);
        Assert.Empty((await Home(db, "CE")).CollegeCatalogue);
        var genre = await Home(db, "CCIS", "Pop");
        Assert.All(genre.Shelf, t => Assert.Equal("CAL", t.College));
        Assert.Equal(ep.Id, Assert.Single(genre.CollegeCatalogue).Id);
    }

    [Fact]
    public async Task AlbumsAndSinglesRespectReleaseTypesAndKeepOlderStandaloneSongsPlayable()
    {
        await using var db = Database();
        var artist = Artist();
        foreach (var type in Enum.GetValues<ReleaseType>())
            db.Tracks.Add(Song(artist, $"Track {type}", new Release { Owner = artist, Title = type.ToString(), ReleaseType = type }));
        var standalone = Song(artist, "Standalone");
        db.Tracks.Add(standalone);
        await db.SaveChangesAsync();

        var home = await Home(db);
        ReleaseType[] types = [ReleaseType.Album, ReleaseType.EP, ReleaseType.Mixtape,
            ReleaseType.LiveAlbum, ReleaseType.SoundtrackScore];
        Assert.Equal(types.Order(), home.NewAlbums.Select(c => c.Type!.Value).Order());
        Assert.Equal(2, home.NewSingles.Count);
        Assert.All(home.NewSingles, c => Assert.Equal(ReleaseType.Single, c.Type));
        Assert.Equal(standalone.Id, Assert.Single(home.NewSingles, c => c.IsStandalone).Track!.Id);
        Assert.Single(home.Queue, t => t.Id == standalone.Id);
    }

    [Fact]
    public async Task PlaylistCardsMatchPublicQueueOrderAndSkipIneligibleSongsAndPrivateLists()
    {
        await using var db = Database();
        var artist = Artist();
        var first = Song(artist, "First");
        var second = Song(artist, "Second");
        var hidden = Song(artist, "Unlisted");
        hidden.Visibility = TrackVisibility.Unlisted;
        var blocked = Song(artist, "Explicit");
        blocked.IsExplicit = true;
        var draft = Song(artist, "Draft", new Release { Owner = artist, Title = "Draft EP", ReleaseType = ReleaseType.EP });
        draft.Visibility = TrackVisibility.Draft;
        foreach (var song in new[] { second, first, hidden, blocked, draft })
            song.CoverImagePath = "art.jpg";
        db.Tracks.AddRange(second, first, hidden, blocked, draft);
        Playlist List(string name, bool shared, params Track[] songs) => new()
        {
            Name = name, OwnerId = "listener", IsPublic = shared,
            PlaylistTracks = songs.Select((t, i) => new PlaylistTrack { Track = t, Position = i }).ToList()
        };
        db.Playlists.AddRange(List("Private", false, first), List("Empty", true),
            List("Unavailable", true, hidden, blocked, draft), List("Public", true, blocked, first, hidden, second));
        db.UserSettings.Add(new UserSetting { UserId = "listener", Key = "expl", Value = "0" });
        await db.SaveChangesAsync();

        var home = await Home(db);
        var playlist = Assert.Single(home.PlaylistsForYou);
        Assert.Equal("Public", playlist.Title);
        Assert.Equal(2, playlist.SongCount);
        Assert.Equal(first.Id, playlist.CoverTrackId);
        Assert.Empty(home.NewAlbums);
        Assert.Equal(2, home.NewSingles.Count);
        Assert.Equal(2, home.CollegeCatalogue.Count);
        Assert.Equal(2, home.MusicForYou.Count);
        var queue = await new CollectionService(db, new UserSettingsService(db))
            .GetAsync("playlist", playlist.Id, null, null, null, "listener");
        Assert.Equal(new[] { first.Id, second.Id }, queue!.Tracks.Select(t => t.Id));
    }

    [Fact]
    public async Task RecommendationsUseTheListenersLikesAndSwitchToNeutralPicksInPrivateMode()
    {
        await using var db = Database();
        var artist = Artist();
        var liked = Song(artist, "Favorite");
        var other = Song(artist, "New song");
        db.Tracks.AddRange(liked, other);
        db.TrackLikes.Add(new TrackLike { Track = liked, UserId = "listener" });
        await db.SaveChangesAsync();
        var picks = (await Home(db)).MusicForYou;
        Assert.Equal(liked.Id, picks[0].Track.Id);
        Assert.Equal("In your liked songs", picks[0].Activity);

        db.UserSettings.Add(new UserSetting { UserId = "listener", Key = "priv", Value = "1" });
        await db.SaveChangesAsync();
        var neutral = (await Home(db)).MusicForYou;
        Assert.Equal(2, neutral.Count);
        Assert.All(neutral, p => Assert.Equal("Campus discovery", p.Activity));
    }

    private static ApplicationDbContext Database()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Users.Add(new ApplicationUser { Id = "listener" });
        return db;
    }

    private static ApplicationUser Artist() => new()
    {
        Id = "artist", ArtistProfile = new ArtistProfile { StageName = "Singer", Status = ArtistStatus.Approved }
    };

    private static Track Song(ApplicationUser artist, string title, Release? release = null) =>
        new() { Title = title, College = "CCIS", Uploader = artist, Release = release, AudioFilePath = "song.wav" };

    private static async Task<HomeViewModel> Home(ApplicationDbContext db, string? college = null, string? genre = null)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "listener")], "test");
        var controller = new HomeController(db, new UserSettingsService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
        var result = Assert.IsType<ViewResult>(await controller.Index(college, genre));
        return Assert.IsType<HomeViewModel>(result.Model);
    }
}

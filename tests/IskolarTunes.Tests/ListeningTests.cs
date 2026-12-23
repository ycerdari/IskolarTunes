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

public class ListeningTests
{
    private static ApplicationDbContext Store() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static T AsListener<T>(T controller) where T : Controller
    {
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "listener")], "test"))
        } };
        return controller;
    }

    [Fact]
    public async Task LibraryPlaylistUsesTheModelLimitAndReturnsTheNewPrivatePlaylist()
    {
        await using var db = Store();
        db.Users.Add(new ApplicationUser { Id = "listener", FullName = "Listener" });
        await db.SaveChangesAsync();
        var library = new LibraryService(db, new UserSettingsService(db));
        var name = new string('a', 100);
        Assert.False((await library.CreatePlaylistAsync("listener", "   ")).Success);
        Assert.False((await library.CreatePlaylistAsync("listener", name + "x")).Success);
        Assert.False((await library.CreateFolderAsync("listener", new string('f', 41))).Success);
        var created = await library.CreatePlaylistAsync("listener", name);
        Assert.True(created.Success);
        var playlist = Assert.Single(await db.Playlists.ToListAsync());
        Assert.Equal(playlist.Id, created.PlaylistId);
        Assert.Equal("listener", playlist.OwnerId);
        Assert.False(playlist.IsPublic);
        Assert.Equal(name, playlist.Name);
    }

    [Fact]
    public async Task HistoryIncludesRepeatsButExcludesPrivateTracksOtherListenersAndRestrictedSongs()
    {
        await using var db = Store();
        var listener = new ApplicationUser { Id = "listener", FullName = "Listener" };
        var artist = new ApplicationUser { Id = "artist", FullName = "Artist",
            ArtistProfile = new ArtistProfile { StageName = "Artist", Status = ArtistStatus.Approved } };
        var clean = new Track { Title = "Clean", Uploader = artist, AudioFilePath = "a.wav" };
        var loud = new Track { Title = "Loud", Uploader = artist, IsExplicit = true, AudioFilePath = "b.wav" };
        var draft = new Track { Title = "Draft", Uploader = artist, Visibility = TrackVisibility.Draft, AudioFilePath = "c.wav" };
        db.Users.Add(listener);
        db.TrackPlays.AddRange(
            new TrackPlay { Track = clean, User = artist },
            new TrackPlay { Track = clean, User = listener, PlayedAt = DateTime.UtcNow.AddDays(-10) },
            new TrackPlay { Track = clean, User = listener },
            new TrackPlay { Track = draft, User = listener },
            new TrackPlay { Track = loud, User = listener });
        await db.SaveChangesAsync();
        var settings = new UserSettingsService(db);
        await settings.SetAsync(listener.Id, "expl", "0");
        var controller = AsListener(new ListeningHistoryController(db, settings));
        var all = Assert.IsType<ListeningHistoryViewModel>(Assert.IsType<ViewResult>(await controller.Index()).Model);
        Assert.Equal(2, all.Count);
        Assert.Equal(1, all.DistinctTracks);
        Assert.All(all.Entries, p => Assert.Equal("Clean", p.Song.Title));
        var week = Assert.IsType<ListeningHistoryViewModel>(Assert.IsType<ViewResult>(await controller.Index(days: 7)).Model);
        Assert.Single(week.Entries);
        Assert.IsType<BadRequestResult>(await controller.Clear(false, default));
        Assert.Equal(5, await db.TrackPlays.CountAsync());
    }

    [Fact]
    public async Task PrivatePlaylistArtUsesTheFirstPermittedCoverInPlaylistOrder()
    {
        await using var db = Store();
        var listener = new ApplicationUser { Id = "listener", FullName = "Listener" };
        var artist = new ApplicationUser { Id = "artist", FullName = "Artist",
            ArtistProfile = new ArtistProfile { StageName = "Artist", Status = ArtistStatus.Approved } };
        var playlist = new Playlist { Name = "Train home", Owner = listener, IsPublic = false };
        Track Song(string title) => new() { Title = title, Uploader = artist, AudioFilePath = title + ".wav",
            CoverImagePath = title + ".jpg" };
        var first = Song("First");
        var draft = Song("Draft");
        draft.Visibility = TrackVisibility.Draft;
        var explicitSong = Song("Explicit");
        explicitSong.IsExplicit = true;
        db.PlaylistTracks.AddRange(
            new PlaylistTrack { Playlist = playlist, Position = 4, Track = Song("Last") },
            new PlaylistTrack { Playlist = playlist, Position = 1, Track = draft },
            new PlaylistTrack { Playlist = playlist, Position = 2, Track = explicitSong },
            new PlaylistTrack { Playlist = playlist, Position = 3, Track = first });
        await db.SaveChangesAsync();
        var settings = new UserSettingsService(db);
        await settings.SetAsync(listener.Id, "expl", "0");
        var library = await new LibraryService(db, settings).GetItemsAsync(listener.Id, "playlists", null, null, null);
        var item = Assert.Single(library.Items, i => i.Kind == LibraryItemKind.Playlist);
        Assert.Equal(first.Id, item.CoverTrackId);
        var service = new CollectionService(db, settings);
        var page = await service.GetAsync("playlist", playlist.Id, null, null, null, listener.Id);
        Assert.Equal(first.Id, page!.PlaylistCoverId);
        Assert.False(page.IsPublicPlaylist);
        Assert.Equal(new[] { "First", "Last" }, page.Tracks.Select(song => song.Title).ToArray());
        Assert.Null(await service.GetAsync("playlist", playlist.Id, null, null, null, artist.Id));
    }

    [Fact]
    public async Task EmptyPrivatePlaylistHasNoCoverAndRemainsOwnerOnly()
    {
        await using var db = Store();
        var listener = new ApplicationUser { Id = "listener", FullName = "Listener" };
        var playlist = new Playlist { Name = "New list", Owner = listener, IsPublic = false };
        db.Playlists.Add(playlist);
        await db.SaveChangesAsync();
        var service = new CollectionService(db, new UserSettingsService(db));
        var page = await service.GetAsync("playlist", playlist.Id, null, null, null, listener.Id);
        Assert.NotNull(page);
        Assert.Empty(page.Tracks);
        Assert.Null(page.PlaylistCoverId);
        Assert.Null(await service.GetAsync("playlist", playlist.Id, null, null, null, "other"));
    }

    [Fact]
    public async Task HistoryRemovalRejectsInvalidReturnFiltersBeforeDeletion()
    {
        await using var db = Store();
        var controller = AsListener(new ListeningHistoryController(db, new UserSettingsService(db)));
        Assert.IsType<BadRequestResult>(await controller.Remove(1, default, page: 0));
        Assert.IsType<BadRequestResult>(await controller.Remove(1, default, days: -1));
        Assert.IsType<BadRequestResult>(await controller.Remove(1, default, q: new string('a', 101)));
    }

    [Theory]
    [InlineData("recents")]
    [InlineData("creator")]
    [InlineData("alphabetical")]
    [InlineData("release-date")]
    [InlineData("recently-added")]
    public async Task LibraryTiesNeverHideItemsOrRepeatThemAcrossPages(string sort)
    {
        await using var db = Store();
        var listener = new ApplicationUser { Id = "listener", FullName = "Listener" };
        var date = DateTime.UtcNow;
        for (int i = 0; i < 65; i++)
            db.Playlists.Add(new Playlist { Owner = listener, Name = "Same", CreatedAt = date });
        db.Folders.Add(new Folder { Owner = listener, Name = "Same", CreatedAt = date });
        await db.SaveChangesAsync();
        var library = new LibraryService(db, new UserSettingsService(db));
        var first = await library.GetItemsAsync(listener.Id, null, sort, null, null);
        var second = await library.GetItemsAsync(listener.Id, null, sort, null, null, 2);
        Assert.True(first.HasMore);
        Assert.False(second.HasMore);
        Assert.Equal(60, first.Items.Count);
        Assert.Equal(7, second.Items.Count);
        Assert.Equal(67, first.Items.Concat(second.Items).Select(i => (i.Kind, i.Id)).Distinct().Count());
    }

    [Fact]
    public async Task FolderFilterSeparatesPlaylistsAndSearchesOnlyOwnedFolders()
    {
        await using var db = Store();
        var listener = new ApplicationUser { Id = "listener", FullName = "Listener" };
        var other = new ApplicationUser { Id = "other", FullName = "Other" };
        db.Folders.AddRange(new Folder { Owner = listener, Name = "Commute" },
            new Folder { Owner = listener, Name = "Study" }, new Folder { Owner = other, Name = "Commute" });
        db.Playlists.Add(new Playlist { Owner = listener, Name = "Commute" });
        await db.SaveChangesAsync();
        var library = new LibraryService(db, new UserSettingsService(db));
        var folders = await library.GetItemsAsync(listener.Id, "folders", null, null, "Commute");
        Assert.Equal(LibraryItemKind.Folder, Assert.Single(folders.Items).Kind);
        var playlists = await library.GetItemsAsync(listener.Id, "playlists", null, null, "Commute");
        Assert.Equal(LibraryItemKind.Playlist, Assert.Single(playlists.Items).Kind);
    }

    [Fact]
    public async Task DiscoveryListsRespectPlayHistoryAndExplicitSettings()
    {
        await using var db = Store();
        var listener = new ApplicationUser { Id = "listener", FullName = "Listener" };
        var artist = new ApplicationUser { Id = "artist", FullName = "Artist",
            ArtistProfile = new ArtistProfile { StageName = "Artist", Status = ArtistStatus.Approved } };
        var heard = new Track { Title = "Heard", Uploader = artist, AudioFilePath = "a.wav" };
        db.TrackPlays.Add(new TrackPlay { Track = heard, User = listener });
        db.Tracks.Add(new Track { Title = "New", Uploader = artist, AudioFilePath = "b.wav" });
        db.Tracks.Add(new Track { Title = "Loud", Uploader = artist, IsExplicit = true, AudioFilePath = "c.wav" });
        await db.SaveChangesAsync();
        var settings = new UserSettingsService(db);
        await settings.SetAsync(listener.Id, "expl", "0");
        var service = new CollectionService(db, settings);
        var unplayed = await service.GetAsync("unplayed", null, null, null, null, listener.Id);
        var frequent = await service.GetAsync("most-played", null, null, null, null, listener.Id);
        Assert.Equal("New", Assert.Single(unplayed!.Tracks).Title);
        Assert.Equal("Heard", Assert.Single(frequent!.Tracks).Title);
    }

    [Fact]
    public async Task FolderChoicesContinueBeyondTheFirstPageAndAreOwnerOnly()
    {
        await using var db = Store();
        var listener = new ApplicationUser { Id = "listener", FullName = "Listener" };
        var artist = new ApplicationUser { Id = "artist", FullName = "Artist",
            ArtistProfile = new ArtistProfile { StageName = "Artist", Status = ArtistStatus.Approved } };
        var folder = new Folder { Owner = listener, Name = "Folder" };
        db.Folders.Add(folder);
        for (int i = 1; i <= 65; i++)
            db.Tracks.Add(new Track { Title = $"Track {i:00}", Uploader = artist, AudioFilePath = "a.wav" });
        await db.SaveChangesAsync();
        var library = new LibraryService(db, new UserSettingsService(db));
        Assert.Null(await library.GetFolderAsync(artist.Id, folder.Id));
        var first = await library.GetFolderAsync(listener.Id, folder.Id);
        var second = await library.GetFolderAsync(listener.Id, folder.Id, choices: 2);
        var filtered = await library.GetFolderAsync(listener.Id, folder.Id, find: "Track 62");
        Assert.True(first!.MoreChoices);
        Assert.False(second!.MoreChoices);
        Assert.Equal(5, second.Options.Count);
        Assert.Contains("Track 62", Assert.Single(filtered!.Options).Label);
    }
}

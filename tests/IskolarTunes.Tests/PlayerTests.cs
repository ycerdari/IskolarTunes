using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public sealed class PlayerTests
{
    [Fact]
    public void ReorderPreservesHiddenSlotsAndRejectsStaleOrForgedSelections()
    {
        var rows = new[] { new PlaylistTrack { TrackId = 5, Position = 1 }, new PlaylistTrack { TrackId = 6, Position = 3 } };
        Assert.False(PlaylistEditor.Reorder(rows, [6, 5], [5, 6]));
        Assert.False(PlaylistEditor.Reorder(rows, [5, 6], [6, 6]));
        Assert.False(PlaylistEditor.Reorder(rows, [5, 6], [6, 7]));
        Assert.Equal(1, rows[0].Position);
        Assert.True(PlaylistEditor.Reorder(rows, [5, 6], [6, 5]));
        Assert.Equal(3, rows[0].Position);
        Assert.Equal(1, rows[1].Position);
    }

    [Fact]
    public async Task PlaylistPagingKeepsOrderAndRespectsPrivateAndExplicitSettings()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var artist = new ApplicationUser { Id = "artist", FullName = "Artist" };
        artist.ArtistProfile = new ArtistProfile { StageName = "Artist", Status = ArtistStatus.Approved };
        var owner = new ApplicationUser { Id = "owner", FullName = "Listener" };
        var list = new Playlist { Owner = owner, IsPublic = false, Name = "Mix" };
        for (int i = 1; i <= 62; i++)
            list.PlaylistTracks.Add(new PlaylistTrack { Position = i, Track = new Track
                { Title = $"Song {i}", Uploader = artist, IsExplicit = i == 2, AudioFilePath = "a.wav" } });
        db.Playlists.Add(list);
        await db.SaveChangesAsync();
        var settings = new UserSettingsService(db);
        await settings.SetAsync(owner.Id, "expl", "0");
        var service = new CollectionService(db, settings);
        Assert.Null(await service.GetAsync("playlist", list.Id, null, null, null, "stranger"));
        var first = await service.GetAsync("playlist", list.Id, null, null, null, owner.Id);
        var second = await service.GetAsync("playlist", list.Id, null, null, null, owner.Id, page: 2);
        Assert.True(first!.HasMore);
        Assert.Equal(60, first.Tracks.Count);
        Assert.Equal("Song 3", first.Tracks[1].Title);
        Assert.False(second!.HasMore);
        Assert.Equal("Song 62", Assert.Single(second.Tracks).Title);
    }
}

using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class SharedPlaybackTests
{
    private static ApplicationDbContext Database() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void RejectInvalidSnapshots()
    {
        Assert.False(SharedPlayback.Valid(new([1, 1], 1, 0, true)));
        Assert.False(SharedPlayback.Valid(new([1, 2], 3, 0, true)));
        Assert.False(SharedPlayback.Valid(new([1], 1, -1, false)));
        Assert.False(SharedPlayback.Valid(new([1], 1, double.NaN, false)));
        Assert.False(SharedPlayback.Valid(new(Enumerable.Range(1, 61).ToArray(), 1, 0, true)));
        Assert.True(SharedPlayback.Valid(new([2, 1], 1, 0, true)));
    }

    [Fact]
    public void RoomsRequireHostAndExpireOnDisconnect()
    {
        var clock = new Clock();
        var rooms = new ListeningRooms(clock);
        var state = new PlaybackState([1], 1, 2, true);
        var code = rooms.Publish("host", null, state)!;
        Assert.Null(rooms.Publish("guest", code, state));
        rooms.End("guest", code);
        Assert.Equal(state, rooms.Read(code)!.State);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Null(rooms.Read(code));
        Assert.Null(rooms.Publish("host", code, state));
        code = rooms.Publish("host", null, state)!;
        rooms.End("host", code);
        Assert.Null(rooms.Read(code));
    }

    [Fact]
    public async Task BookmarksRejectStaleEditsAndKeepAccountsSeparate()
    {
        await using var db = Database();
        var service = new SharedPlayback(db);
        var state = new PlaybackState([1], 1, 2, true);
        var revision = await service.Save("me", Guid.Empty, state, default);
        Assert.NotNull(revision);
        Assert.Null(await service.Save("me", Guid.Empty, state, default));
        Assert.Null(await service.Save("other", revision.Value, null, default));
        Assert.Single(db.PlaybackBookmarks);
        Assert.Equal(Guid.Empty, await service.Save("me", revision.Value, null, default));
        Assert.Empty(db.PlaybackBookmarks);
    }

    [Fact]
    public async Task PrivateOrUnavailableSongsCannotBeShared()
    {
        await using var db = Database();
        var artist = new ApplicationUser { Id = "artist", ArtistProfile = new ArtistProfile { StageName = "Performer", Status = ArtistStatus.Approved } };
        db.Users.Add(new ApplicationUser { Id = "listener" });
        for (int i = 1; i <= 3; i++)
            db.Tracks.Add(new Track { Id = i, Title = "Test", Uploader = artist, DurationSeconds = 6,
                IsExplicit = i == 2, Visibility = i == 3 ? TrackVisibility.Unlisted : TrackVisibility.Public });
        await db.SaveChangesAsync();
        var service = new SharedPlayback(db);
        var settings = new UserSettingsService(db);
        await settings.SetAsync("listener", "expl", "0");
        var state = new PlaybackState([3, 2, 1], 1, 20, false);
        var allowed = await service.Filter("listener", state, default);
        Assert.Equal(1, Assert.Single(allowed!.Ids));
        Assert.Equal(6, allowed.Seconds);
        Assert.Null(await service.Filter("listener", state with { TrackId = 2 }, default));
        await settings.SetAsync("listener", "priv", "1");
        Assert.Null(await service.Filter("listener", state, default));
    }

    [Fact]
    public async Task AccessIsCheckedAgainAfterRevocation()
    {
        await using var db = Database();
        db.Playlists.Add(new Playlist { Id = 1, Owner = new ApplicationUser { Id = "owner" }, Name = "Test" });
        var guest = new PlaylistGuest { UserId = "member", PlaylistId = 1 };
        db.PlaylistGuests.Add(guest);
        await db.SaveChangesAsync();
        Assert.True(await PlaylistSharing.Invited(db, 1, "member"));
        Assert.Empty(db.EditableBy("member"));
        guest.CanEdit = true;
        await db.SaveChangesAsync();
        Assert.Single(db.EditableBy("member"));
        db.PlaylistGuests.Remove(guest);
        await db.SaveChangesAsync();
        Assert.Empty(db.EditableBy("member"));
        Assert.Single(db.EditableBy("owner"));
    }
}

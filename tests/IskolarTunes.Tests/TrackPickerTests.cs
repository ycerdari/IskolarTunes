using System.Security.Claims;
using System.Text.Json;
using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class TrackPickerTests
{
    private static ApplicationDbContext Catalogue(int count = 3)
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var artist = new ApplicationUser { Id = "artist", ArtistProfile = new ArtistProfile
            { Status = ArtistStatus.Approved, StageName = "Campus Band" } };
        db.Users.Add(new ApplicationUser { Id = "listener" });
        for (var i = 1; i <= count; ++i)
            db.Tracks.Add(new Track { Id = i, Title = $"Song {i:D3}", Uploader = artist,
                AudioFilePath = "private.wav", FileFormat = "wav", CoverImagePath = i == 1 ? "private.jpg" : null });
        db.SaveChanges();
        return db;
    }

    private static TrackPickerController Picker(ApplicationDbContext db, string user = "listener", bool artist = false)
    {
        var identity = new ClaimsIdentity("test");
        if (user != "") identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user));
        if (artist) identity.AddClaim(new Claim(ClaimTypes.Role, RoleNames.Artist));
        return new(db, new UserSettingsService(db)) { ControllerContext = new ControllerContext {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } } };
    }

    [Fact]
    public async Task ResultsPageThroughLargeCataloguesWithoutLeakingStorageNames()
    {
        await using var db = Catalogue(213);
        var picker = Picker(db);
        JsonElement Read(IActionResult action) => JsonSerializer.SerializeToElement(Assert.IsType<JsonResult>(action).Value,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var first = Read(await picker.Songs("report", search: " Campus Band "));
        Assert.Equal(30, first.GetProperty("tracks").GetArrayLength());
        Assert.True(first.GetProperty("more").GetBoolean());
        Assert.True(first.GetProperty("tracks")[0].GetProperty("hasCover").GetBoolean());
        Assert.DoesNotContain("private", first.ToString());
        var last = Read(await picker.Songs("report", page: 8));
        Assert.Equal(3, last.GetProperty("tracks").GetArrayLength());
        Assert.False(last.GetProperty("more").GetBoolean());
        var found = Read(await picker.Songs("dedication", search: "Song 213"));
        Assert.Equal(213, found.GetProperty("tracks")[0].GetProperty("id").GetInt32());
        Assert.IsType<BadRequestResult>(await picker.Songs("report", page: 0));
        Assert.IsType<BadRequestResult>(await picker.Songs("report", search: new string('a',101)));
        Assert.IsType<BadRequestResult>(await picker.Songs("other"));
        Assert.IsType<ChallengeResult>(await Picker(db,"").Songs("report"));
    }

    [Fact]
    public async Task PlaylistChoicesRequireEditAccessAndExcludeMembers()
    {
        await using var db = Catalogue();
        db.Playlists.Add(new Playlist { Id = 7, OwnerId = "artist", IsPublic = false, Name = "Draft" });
        db.PlaylistTracks.Add(new PlaylistTrack { PlaylistId = 7, TrackId = 2, Position = 1 });
        var guest = new PlaylistGuest { PlaylistId = 7, UserId = "listener" };
        db.PlaylistGuests.Add(guest);
        await db.SaveChangesAsync();
        var picker = Picker(db);
        Assert.IsType<NotFoundResult>(await picker.Songs("playlist", 7));
        guest.CanEdit = true;
        await db.SaveChangesAsync();
        Assert.IsType<JsonResult>(await picker.Songs("playlist", 7));
        var choices = await TrackPicker.PageAsync(TrackPicker.Eligible(db, true, "playlist", "listener", 7));
        Assert.Equal(new[] {1,3}, choices.Select(t => t.Id));
        Assert.IsType<NotFoundResult>(await picker.Songs("playlist", 8));
    }

    [Fact]
    public async Task ContextRulesAndExplicitPreferencesAlsoApplyToSearch()
    {
        await using var db = Catalogue(5);
        db.Tracks.Single(t => t.Id == 2).IsExplicit = true;
        db.Tracks.Single(t => t.Id == 3).Visibility = TrackVisibility.Draft;
        db.Tracks.Single(t => t.Id == 4).OwnerDeletedAt = DateTime.UtcNow;
        db.Tracks.Single(t => t.Id == 5).ActiveTakedownReportId = 3;
        db.UserSettings.AddRange(new UserSetting { UserId = "artist", Key = "allowded", Value = "0" },
            new UserSetting { UserId = "listener", Key = "expl", Value = "0" });
        await db.SaveChangesAsync();
        var picker = Picker(db);
        Assert.IsType<ForbidResult>(await picker.Songs("audition"));
        Assert.IsType<JsonResult>(await Picker(db,"artist",true).Songs("audition"));
        Assert.Empty(await TrackPicker.PageAsync(TrackPicker.Eligible(db,true,"audition","listener")));
        Assert.Single(await TrackPicker.PageAsync(TrackPicker.Eligible(db,true,"audition","artist")));
        foreach (var scope in new[] {"dedication", "capsule"})
            Assert.Empty(await TrackPicker.PageAsync(TrackPicker.Eligible(db,true,scope), selectedId: 1));
        var result = Assert.IsType<JsonResult>(await picker.Songs("report"));
        Assert.Equal(1, JsonSerializer.SerializeToElement(result.Value).GetProperty("tracks").GetArrayLength());
        Assert.Equal(2, (await TrackPicker.PageAsync(TrackPicker.Eligible(db,true,"report"))).Count);
    }
}

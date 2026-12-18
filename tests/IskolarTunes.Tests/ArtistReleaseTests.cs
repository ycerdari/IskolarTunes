using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public sealed class ArtistReleaseTests
{
    private static ApplicationDbContext Database() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static ApplicationUser Artist(string id)
    {
        var user = new ApplicationUser { Id = id, FullName = "Listener name", Bio = "Listener bio", College = "CCIS" };
        user.ArtistProfile = new ArtistProfile { User = user, Status = ArtistStatus.Approved, StageName = "Stage " + id };
        return user;
    }

    private static Track Song(Release release, int number, TrackVisibility visibility = TrackVisibility.Public) =>
        new()
        {
            Title = $"Track {number}", Release = release, Uploader = release.Owner,
            DurationSeconds = 61, Visibility = visibility, FileFormat = "mp3", AudioFilePath = "sample.mp3",
            UploadedAt = new DateTime(2026, 1, 1).AddMinutes(number)
        };

    public static IEnumerable<object[]> AllTypes() =>
        Enum.GetValues<ReleaseType>().Select(type => new object[] { type });

    [Theory]
    [MemberData(nameof(AllTypes))]
    public async Task ReleaseListsPlayableSongsAndOnlyRelatedVisibleReleases(ReleaseType type)
    {
        await using var db = Database();
        var artist = Artist("a");
        var release = new Release { Owner = artist, Title = "First", ReleaseType = type,
            CustomTypeName = type == ReleaseType.Others ? "Split EP" : null };
        var second = new Release { Owner = artist, Title = "Other" };
        var hidden = new Release { Owner = artist, Title = "Unpublished" };
        var someoneElse = new Release { Owner = Artist("b"), Title = "Different artist" };
        var draft = Song(release, 0, TrackVisibility.Draft);
        draft.CoverImagePath = "private.png";
        var first = Song(release, 1);
        first.CoverImagePath = "art.jpg";
        var explicitSong = Song(release, 4);
        explicitSong.IsExplicit = true;
        db.Tracks.AddRange(draft, Song(release, 2), first, Song(release, 3, TrackVisibility.Unlisted),
            explicitSong, Song(second, 1), Song(hidden, 1, TrackVisibility.Draft), Song(someoneElse, 1));
        db.UserSettings.Add(new UserSetting { User = new ApplicationUser { Id = "viewer" }, Key = "expl", Value = "0" });
        await db.SaveChangesAsync();

        var service = new CollectionService(db, new UserSettingsService(db));
        var model = await service.GetAsync("release", release.Id, null, null, null, "viewer");
        Assert.NotNull(model);
        Assert.Equal("Stage a", model.Creator);
        Assert.Equal(artist.Id, model.ReleaseArtistId);
        Assert.Equal(type == ReleaseType.Others ? "Split EP" : CollectionService.ReleaseTypeLabel(type), model.Label);
        Assert.Equal(first.Id, model.ReleaseCoverId);
        Assert.Equal("2 songs · 2 min 2 sec", model.Summary);
        Assert.Equal(new[] { "Track 1", "Track 2" }, model.Tracks.Select(t => t.Title));
        Assert.All(model.Tracks, t => Assert.Equal(artist.Id, t.ArtistId));
        Assert.Equal(second.Id, Assert.Single(model.MoreByArtist).Id);
        Assert.Null(await service.GetAsync("release", hidden.Id, null, null, null, "viewer"));
    }

    [Fact]
    public async Task LastPageKeepsReleaseTotalsArtworkAndNumbering()
    {
        await using var db = Database();
        var release = new Release { Owner = Artist("artist"), Title = "Concert" };
        var songs = Enumerable.Range(1, 61).Select(i => Song(release, i)).ToList();
        songs[0].CoverImagePath = "first.jpg";
        db.Tracks.AddRange(songs);
        await db.SaveChangesAsync();
        var service = new CollectionService(db, new UserSettingsService(db));
        var page = await service.GetAsync("release", release.Id, null, null, null, "viewer", page: 2);
        Assert.NotNull(page);
        Assert.False(page.HasMore);
        Assert.Equal(61, Assert.Single(page.Tracks).Position);
        Assert.Equal("61 songs · 62 min 1 sec", page.Summary);
        Assert.Equal(songs[0].Id, page.ReleaseCoverId);
    }

    [Fact]
    public async Task StudioEditsLeaveListenerProfileLinksAndPrivacyAlone()
    {
        await using var db = Database();
        var artist = Artist("a");
        artist.PublicFields = ProfileField.FullName;
        var other = new Release { Owner = Artist("b"), Title = "Other" };
        db.Releases.Add(other);
        db.UserSocialLinks.Add(new UserSocialLink { User = artist, Platform = SocialPlatform.Discord, Value = "personal" });
        await db.SaveChangesAsync();

        var service = new ArtistSettingsService(db);
        var input = new ArtistSettingsUpdateInput { StageName = "Public artist", College = "CAL", Bio = "Public bio",
            Links = [new LinkInput { Platform = "Other", Label = "Band", Value = "https://example.com/", IsPublic = true }],
            PickReleaseId = other.Id };
        Assert.False((await service.SaveProfileAsync(artist.Id, input, null, false)).Succeeded);
        input.PickReleaseId = null;
        Assert.True((await service.SaveProfileAsync(artist.Id, input, "artist.jpg", false)).Succeeded);
        db.ChangeTracker.Clear();
        var saved = await db.Users.SingleAsync(u => u.Id == artist.Id);
        Assert.Equal(ProfileField.FullName, saved.PublicFields);
        Assert.Equal("Listener bio", saved.Bio);
        Assert.Equal("CCIS", saved.College);
        Assert.Equal("personal", (await db.UserSocialLinks.SingleAsync()).Value);
        var studio = await service.LoadProfileAsync(artist.Id);
        Assert.Equal("artist.jpg", studio!.ProfilePhotoPath);
        var profile = await new ProfileService(db, null!).GetPublicAsync(artist.Id, "viewer");
        Assert.Equal("Public bio", profile!.Bio);
        Assert.Equal("Band", Assert.Single(profile.Links).Name);
    }
}

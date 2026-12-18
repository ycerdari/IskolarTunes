using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public sealed class CatalogueTests
{
    [Fact]
    public async Task CountsLinkablePublicSongsOnceAcrossLegacyAndCurrentGenres()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var genres = GenreCatalog.Names.Select(name => new Genre { Name = name }).ToList();
        db.Genres.AddRange(genres);
        var artist = new ApplicationUser { Id = "artist", College = "CCIS", PublicFields = ProfileField.FullName };
        artist.ArtistProfile = new ArtistProfile { User = artist, StageName = "Stage", Status = ArtistStatus.Approved };
        var listener = new ApplicationUser { Id = "listener" };
        var release = new Release { Owner = artist, Title = "First EP", ReleaseType = ReleaseType.EP };
        var song = Song(artist, release, "Concert", TrackVisibility.Public);
        song.FirstPublishedAt = DateTime.UtcNow.AddDays(-10);
        song.PlayCount = 4;
        var draft = Song(artist, release, "Rehearsal", TrackVisibility.Draft);
        var unlisted = Song(artist, release, "Unlisted", TrackVisibility.Unlisted);
        var archived = Song(artist, new Release { Owner = artist, Title = "Archived", AdminDeletedAt = DateTime.UtcNow },
            "Archived concert", TrackVisibility.Public);
        song.TrackGenres.Add(new TrackGenre { Genre = genres.Single(g => g.Name == "Pop") });
        song.TrackGenres.Add(new TrackGenre { Genre = genres.Single(g => g.Name == "Other"), CustomName = "Jazz" });
        db.Tracks.AddRange(song, draft, unlisted, archived);
        db.TrackLikes.AddRange(new TrackLike { Track = song, User = listener }, new TrackLike { Track = draft, User = listener });
        db.Dedications.AddRange(
            new Dedication { Track = song, FromUser = listener, ToName = "Class A", Message = "Thank you!" },
            new Dedication { Track = song, FromUser = listener, ToName = "Class B", Message = "For you" });
        await db.SaveChangesAsync();

        var catalogue = await new CatalogueService(db, new UserSettingsService(db)).GetAsync(listener.Id);
        Assert.Equal(1, catalogue.PublicSongCount);
        Assert.Equal(0, catalogue.NewThisWeek);
        Assert.Equal(1, catalogue.PlayedSongs);
        Assert.Equal(1, catalogue.LikedSongCount);
        Assert.Equal(1, catalogue.DedicatedSongCount);
        Assert.Equal(44, catalogue.Genres.Count);
        Assert.Equal(14, catalogue.ReleaseTypes.Count);
        Assert.Equal(Colleges.Filters, catalogue.Colleges.Select(college => college.Value));
        Assert.Equal(1, catalogue.Genres.Single(g => g.Name == "Pop").SongCount);
        Assert.Equal(1, catalogue.Genres.Single(g => g.Name == "Jazz").SongCount);
        Assert.Equal(0, catalogue.Genres.Single(g => g.Name == "Blues").SongCount);
        Assert.Equal(1, catalogue.ReleaseTypes.Single(t => t.Value == "EP").SongCount);
        Assert.Equal(1, catalogue.Colleges.Single(c => c.Value == "CCIS").SongCount);
        var tile = Assert.Single(catalogue.Artists);
        Assert.Equal(1, tile.SongCount);
        Assert.True(string.IsNullOrEmpty(tile.College));
    }

    private static Track Song(ApplicationUser artist, Release release, string title, TrackVisibility visibility) =>
        new() { Title = title, Uploader = artist, Release = release, Genre = "Pop", College = "CCIS",
            AudioFilePath = "fixture.wav", FileFormat = "wav", Visibility = visibility };
}

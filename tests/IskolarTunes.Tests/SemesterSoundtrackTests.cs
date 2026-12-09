using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;

namespace IskolarTunes.Tests;

public class SemesterSoundtrackTests
{
    private static SemesterTrack Track(int id, int seconds, string artist = "artist", int plays = 0) =>
        new(id, $"Track {id}", artist, artist, "CCIS", seconds, "Lo-fi", false, plays);

    [Fact]
    public void AllActivityGenresExistInTheSeededCatalog()
    {
        Assert.All(SemesterSoundtrack.Activities.SelectMany(a => a.Genres), genre => Assert.Contains(genre, GenreCatalog.Names));
    }

    [Fact]
    public void QueueNeverExceedsBudgetAndIgnoresDuplicateOrInvalidDurations()
    {
        var tracks = new[] { Track(1, 400), Track(1, 400), Track(2, 500), Track(3, 0), Track(4, -1), Track(5, 901) };
        var mix = SemesterSoundtrack.Build(tracks, [], 15, false);
        Assert.Equal(900, mix.TotalSeconds);
        Assert.Equal(2, mix.Tracks.Count);
        Assert.Equal(2, mix.Tracks.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public void DifferentArtistsGetATurnBeforeRepeatingAnArtist()
    {
        var mix = SemesterSoundtrack.Build([Track(1, 200, "a"), Track(2, 200, "a"), Track(3, 200, "b", 100)], [], 15, false);
        Assert.Equal(new[] { 1, 3, 2 }, mix.Tracks.Select(t => t.Id).ToArray());
    }

    [Fact]
    public void FallbackIsOptInAndCannotRepeatAMatchingTrack()
    {
        var matched = new[] { Track(1, 300) };
        var fallback = new[] { Track(1, 300), Track(2, 400) };
        Assert.Single(SemesterSoundtrack.Build(matched, fallback, 15, false).Tracks);
        var mix = SemesterSoundtrack.Build(matched, fallback, 15, true);
        Assert.Equal(new[] { 1, 2 }, mix.Tracks.Select(t => t.Id).ToArray());
        Assert.Equal(1, mix.MatchingCount);
        Assert.Equal(700, mix.TotalSeconds);
    }

    [Fact]
    public void InvalidChoicesAndEmptyCatalogAreSafe()
    {
        Assert.Null(SemesterSoundtrack.FindActivity("invalid"));
        Assert.False(SemesterSoundtrack.ValidDuration(0));
        Assert.Empty(SemesterSoundtrack.Build([Track(1, 100)], [], int.MaxValue, false).Tracks);
        Assert.Equal(0, SemesterSoundtrack.Build([], [], 30, true).TotalSeconds);
    }

    [Fact]
    public void QueueHasAnUpperTrackLimit()
    {
        var mix = SemesterSoundtrack.Build(Enumerable.Range(1, 50).Select(i => Track(i, 10)), [], 90, false);
        Assert.Equal(SemesterSoundtrack.MaxTracks, mix.Tracks.Count);
    }

    [Fact]
    public void LegacyAndMultiGenreMetadataAreBothSupported()
    {
        var tracks = new[] {
            new Track { Id = 1, Genre = "Jazz" },
            new Track { Id = 2, TrackGenres = [new TrackGenre { Genre = new Genre { Name = "Lo-fi" } }] },
            new Track { Id = 3, TrackGenres = [new TrackGenre { Genre = new Genre { Name = "Other" }, CustomName = "Jazz" }] },
            new Track { Id = 4, Genre = "Metal" }
        };
        Assert.Equal(new[] { 1, 2, 3 }, SemesterSoundtrack.MatchGenres(tracks.AsQueryable(), ["Jazz", "Lo-fi"]).Select(t => t.Id).ToArray());
    }

    [Fact]
    public void IneligibleTracksAreExcludedBeforeRecommendation()
    {
        var artist = new ApplicationUser { Id = "artist", ArtistProfile = new ArtistProfile { StageName = "Artist", Status = ArtistStatus.Approved } };
        var tracks = new[] {
            new Track { Id = 1, Uploader = artist, DurationSeconds = 100 },
            new Track { Id = 2, Uploader = artist, DurationSeconds = 100, Visibility = TrackVisibility.Unlisted },
            new Track { Id = 3, Uploader = artist, DurationSeconds = 100, IsExplicit = true },
            new Track { Id = 4, Uploader = artist, DurationSeconds = 0 },
            new Track { Id = 5, Uploader = artist, DurationSeconds = 901 },
            new Track { Id = 6, Uploader = artist, DurationSeconds = 100, AdminDeletedAt = DateTime.UtcNow }
        };
        Assert.Equal(new[] { 1 }, SemesterSoundtrack.Eligible(tracks.AsQueryable(), 900).Select(t => t.Id).ToArray());
    }
}

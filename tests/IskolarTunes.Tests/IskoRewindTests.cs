using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class IskoRewindTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void InclusiveManilaDatesBecomeExclusiveUtcRange()
    {
        Assert.True(IskoRewind.TryPeriod("2026-06-01", "2026-06-30", Now, out var period));
        Assert.Equal(new DateTime(2026, 5, 31, 16, 0, 0, DateTimeKind.Utc), period.FromUtc!.Value);
        Assert.Equal(new DateTime(2026, 6, 30, 16, 0, 0, DateTimeKind.Utc), period.UntilUtc);
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-09")]
    [InlineData("2026-06-30", "2026-06-01")]
    [InlineData("", "2026-06-01")]
    [InlineData("invalid", "2026-06-01")]
    public void InvalidPeriodsAreRejected(string from, string to) =>
        Assert.False(IskoRewind.TryPeriod(from, to, Now, out _));

    [Fact]
    public void AllTimeAndTodayExcludeFutureEvents()
    {
        Assert.True(IskoRewind.TryPeriod(null, null, Now, out var all));
        Assert.Null(all.FromUtc);
        Assert.Equal(Now, all.UntilUtc);
        Assert.True(IskoRewind.TryPeriod("2026-12-08", "2026-12-08", Now, out var today));
        Assert.Equal(Now, today.UntilUtc);
    }

    [Fact]
    public void SummaryUsesDistinctArtistsAndNamedCollegesAndLimitsSoundtrack()
    {
        var rows = Enumerable.Range(1, 15).Select(i => new RewindTrack(i, $"Track {i}",
            i <= 10 ? "a" : "b", i <= 10 ? "Artist A" : "Artist B", i <= 10 ? "CCIS" : "Other",
            "OPM", 180, false, i, Now.AddDays(-i))).ToArray();
        var summary = IskoRewind.Summarize(rows);
        Assert.Equal(120L, summary.Plays);
        Assert.Equal(15, summary.Tracks);
        Assert.Equal(2, summary.Artists);
        Assert.Equal(1, summary.Colleges);
        Assert.Equal(12, summary.Soundtrack.Count);
        Assert.Equal(15, summary.Soundtrack[0].Id);
        Assert.Equal("b", summary.TopArtists[0].Id);
        Assert.Equal(Now.AddDays(-15), summary.FirstPlayUtc!.Value);
    }

    [Fact]
    public async Task QueryExcludesOtherListenersOwnTracksNonPublicAndOutOfRangePlays()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        ApplicationUser Artist(string id) => new() { Id = id, FullName = id,
            ArtistProfile = new ArtistProfile { StageName = id, Status = ArtistStatus.Approved } };
        var listener = Artist("listener");
        var artist = Artist("artist");
        var other = Artist("other");
        var track = new Track { Title = "Public", Uploader = artist, AudioFilePath = "public.wav", College = "CAL" };
        var draft = new Track { Title = "Draft", Uploader = artist, AudioFilePath = "draft.wav", Visibility = TrackVisibility.Draft };
        var own = new Track { Title = "Own", Uploader = listener, AudioFilePath = "own.wav" };
        db.Users.AddRange(listener, artist, other);
        db.Tracks.AddRange(track, draft, own);
        await db.SaveChangesAsync();
        var day = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        db.TrackPlays.AddRange(
            new TrackPlay { TrackId = track.Id, UserId = listener.Id, PlayedAt = day },
            new TrackPlay { TrackId = track.Id, UserId = listener.Id, PlayedAt = day.AddHours(2) },
            new TrackPlay { TrackId = track.Id, UserId = other.Id, PlayedAt = day },
            new TrackPlay { TrackId = draft.Id, UserId = listener.Id, PlayedAt = day },
            new TrackPlay { TrackId = own.Id, UserId = listener.Id, PlayedAt = day },
            new TrackPlay { TrackId = track.Id, UserId = listener.Id, PlayedAt = day.AddDays(-2) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.True(IskoRewind.TryPeriod("2026-06-01", "2026-06-30", Now, out var period));
        var rows = await IskoRewind.TrackSummaries(db, listener.Id, period, true).ToListAsync();
        Assert.Equal(2, Assert.Single(rows).Plays);
        Assert.Equal(track.Id, rows[0].Id);
        (await db.Tracks.SingleAsync(t => t.Id == track.Id)).IsExplicit = true;
        await db.SaveChangesAsync();
        Assert.Empty(await IskoRewind.TrackSummaries(db, listener.Id, period, false).ToListAsync());
        Assert.Empty(await IskoRewind.EligiblePlays(db, listener.Id, period, false).ToListAsync());
    }
}

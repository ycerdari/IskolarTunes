using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

// Artist-facing reads only. Publishing and recovery still use their own tracked queries.
public sealed class StudioLibrary(ApplicationDbContext db, string owner)
{
    private IQueryable<Track> Owned => db.Tracks.AsNoTracking().Where(t => t.UploaderId == owner);

    private static IQueryable<StudioRecording> Rows(IQueryable<Track> tracks) =>
        tracks.Select(t => new StudioRecording
        {
            Id = t.Id, Title = t.Title, UploadedAt = t.UploadedAt, Visibility = t.Visibility,
            HasCover = t.CoverImagePath != null && t.CoverImagePath != "",
            HasStory = t.CampusLandmarkCode != null, Genre = t.Genre, IsExplicit = t.IsExplicit,
            ReleaseTitle = t.Release == null ? null : t.Release.Title, FeaturedArtists = t.FeaturedArtists,
            DurationSeconds = t.DurationSeconds, FileFormat = t.FileFormat, OriginalFileName = t.OriginalFileName,
            PlayCount = t.PlayCount, Likes = t.Likes.Count()
        });

    public async Task<StudioDashboardViewModel> DashboardAsync(string stageName, int days, DateTime now, CancellationToken ct = default)
    {
        if (days is not (7 or 28)) throw new ArgumentOutOfRangeException(nameof(days));
        var first = TimeHelper.ToManila(now).Date.AddDays(1 - days);
        var startUtc = first - TimeHelper.ManilaOffset;
        var plays = db.TrackPlays.AsNoTracking().Where(p => p.Track!.UploaderId == owner && p.PlayedAt <= now);
        var period = plays.Where(p => p.PlayedAt >= startUtc);
        var tracks = Owned;

        // Scalar subqueries avoid multiplying rows by joining plays, likes and followers.
        var totals = await db.ArtistProfiles.Where(a => a.UserId == owner).Select(a => new
        {
            Tracks = tracks.Count(),
            Public = tracks.Count(t => t.Visibility == TrackVisibility.Public),
            Plays = tracks.Sum(t => (long?)t.PlayCount) ?? 0,
            Likes = db.TrackLikes.LongCount(l => l.Track!.UploaderId == owner),
            Followers = db.Follows.Count(f => f.ArtistProfileId == a.Id),
            Listeners = period.Select(p => p.UserId).Distinct().Count()
        }).SingleAsync(ct);

        var offset = TimeHelper.ManilaOffset.TotalHours;
        var byDay = await period.GroupBy(p => p.PlayedAt.AddHours(offset).Date)
            .Select(g => new { Day = g.Key, Plays = g.LongCount() })
            .ToDictionaryAsync(x => x.Day, x => x.Plays, ct);
        var daily = Enumerable.Range(0, days).Select(i => first.AddDays(i))
            .Select(d => new StudioDay(d, byDay.GetValueOrDefault(d))).ToArray();
        var ranking = await period.GroupBy(p => new { p.TrackId, p.Track!.Title })
            .Select(g => new { g.Key.TrackId, g.Key.Title, Plays = g.LongCount(),
                Listeners = g.Select(p => p.UserId).Distinct().Count() })
            .OrderByDescending(x => x.Plays).ThenBy(x => x.TrackId).Take(3)
            .Select(x => new StudioHit(x.TrackId, x.Title, x.Plays, x.Listeners)).ToListAsync(ct);

        return new StudioDashboardViewModel
        {
            StageName = stageName, TrackCount = totals.Tracks, PublicTrackCount = totals.Public,
            TotalPlays = totals.Plays, FollowerCount = totals.Followers, TotalLikes = totals.Likes,
            UniqueListeners = totals.Listeners, Days = daily, TopTracks = ranking,
            RecentUploads = await Rows(tracks.OrderByDescending(t => t.UploadedAt).ThenByDescending(t => t.Id)
                .Take(3)).ToListAsync(ct),
            RecentActivity = await plays.OrderByDescending(p => p.PlayedAt).ThenByDescending(p => p.Id)
                .Take(5).Select(p => new StudioActivityViewModel
                {
                    TrackTitle = p.Track!.Title, PlayedAt = p.PlayedAt
                }).ToListAsync(ct),
            ModerationNotice = await db.Notifications
                .Where(n => n.UserId == owner && n.Type == NotificationType.TrackModeration && !n.IsDeleted && !n.IsRead)
                .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
                .Select(n => n.Text).FirstOrDefaultAsync(ct)
        };
    }

    public async Task<StudioCatalog> CatalogAsync(string? q, string? status, string? sort, int page, CancellationToken ct = default)
    {
        var term = q?.Trim() ?? "";
        status = status is "Public" or "Unlisted" or "Draft" or "TakenDown" ? status : "";
        sort = sort is "title" or "plays" or "likes" ? sort : "newest";
        if (status == "TakenDown")
        {
            // The ordinary Track filter hides takedowns. Project only the artist-facing decision.
            // Never expose a recording, file path, reporter, other account or administrative archive.
            var locked = db.Tracks.IgnoreQueryFilters().AsNoTracking()
                .Where(t => t.UploaderId == owner && t.ActiveTakedownReportId != null
                    && t.AdminDeletedAt == null && t.OwnerDeletedAt == null && t.Uploader != null
                    && t.Uploader.AdminSuspendedAt == null && t.Uploader.AdminArchivedAt == null
                    && (t.Release == null || t.Release.AdminDeletedAt == null));
            if (term.Length > 0) locked = locked.Where(t => t.Title.Contains(term));
            var result = new StudioCatalog(term, status, "newest", page, await locked.CountAsync(ct));
            var decisions = await locked.OrderByDescending(t => t.ActiveTakedownReportId).ThenByDescending(t => t.Id)
                .Skip(result.Skip).Take(StudioCatalog.Size)
                .Select(t => new StudioDecision(t.Title, db.TakedownReports
                    .Where(r => r.Id == t.ActiveTakedownReportId && r.TrackId == t.Id)
                    .Select(r => r.DecisionNote).FirstOrDefault())).ToListAsync(ct);
            return result with { Decisions = decisions };
        }

        var tracks = Owned;
        if (status.Length > 0)
        {
            var visibility = Enum.Parse<TrackVisibility>(status);
            tracks = tracks.Where(t => t.Visibility == visibility);
        }
        if (term.Length > 0)
            tracks = tracks.Where(t => t.Title.Contains(term) || (t.Genre != null && t.Genre.Contains(term))
                || (t.Release != null && t.Release.Title.Contains(term))
                || (t.FeaturedArtists != null && t.FeaturedArtists.Contains(term))
                || t.TrackGenres.Any(g => g.Genre.Name.Contains(term)
                    || (g.CustomName != null && g.CustomName.Contains(term))));
        var catalog = new StudioCatalog(term, status, sort, page, await tracks.CountAsync(ct));
        var ordered = sort switch
        {
            "title" => tracks.OrderBy(t => t.Title),
            "plays" => tracks.OrderByDescending(t => t.PlayCount),
            "likes" => tracks.OrderByDescending(t => t.Likes.Count()),
            _ => tracks.OrderByDescending(t => t.UploadedAt)
        };
        return catalog with { Items = await Rows(ordered.ThenByDescending(t => t.Id)
            .Skip(catalog.Skip).Take(StudioCatalog.Size)).ToListAsync(ct) };
    }
}

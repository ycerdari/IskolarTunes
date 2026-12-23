using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class AdminDashboardService(ApplicationDbContext db)
{
    public async Task<AdminDashboardViewModel> GetAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var first = TimeHelper.ToManila(now).Date.AddDays(-6);
        var startUtc = first - TimeHelper.ManilaOffset;
        var hours = TimeHelper.ManilaOffset.TotalHours;
        var accounts = db.Users.IgnoreQueryFilters();
        var pending = db.ArtistProfiles.IgnoreQueryFilters()
            .Where(p => p.Status == ArtistStatus.Pending && p.User.AdminSuspendedAt == null && p.User.AdminArchivedAt == null);
        var tracks = db.Tracks.IgnoreQueryFilters().Where(t => t.OwnerDeletedAt == null);

        // One row of independent subqueries avoids joining collections or issuing one request per tile.
        // The signed-in admin supplies the anchor row, including when there is no activity.
        var counts = await accounts.OrderBy(u => u.Id).Select(_ => new
        {
            Accounts = accounts.Count(),
            ActiveAccounts = accounts.Count(u => u.AdminSuspendedAt == null && u.AdminArchivedAt == null),
            PendingArtists = pending.Count(),
            SubmittedArtists = pending.Count(p => p.User.EmailConfirmed && p.SubmissionId != null),
            OpenTrackReports = db.TakedownReports.IgnoreQueryFilters().Count(r => r.Status == ModerationReportStatus.Open),
            OpenDedicationReports = db.DedicationReports.IgnoreQueryFilters().Count(r => r.Status == ModerationReportStatus.Open),
            Tracks = tracks.Count(),
            HeldTracks = tracks.Count(t => t.ActiveTakedownReportId != null),
            Releases = db.Releases.IgnoreQueryFilters().Count(),
            Playlists = db.Playlists.IgnoreQueryFilters().Count(),
            Folders = db.Folders.IgnoreQueryFilters().Count(),
            Dedications = db.Dedications.IgnoreQueryFilters().Count(d => d.OwnerDeletedAt == null),
            PendingMediaRemovals = db.TrackMediaRemovals.Count()
        }).FirstOrDefaultAsync(cancellationToken);
        if (counts == null) return new AdminDashboardViewModel { CheckedUtc = now };

        var signups = await accounts.Where(u => u.CreatedAt >= startUtc && u.CreatedAt <= now)
            .GroupBy(u => u.CreatedAt.AddHours(hours).Date)
            .Select(g => new { Day = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Day, x => x.Total, cancellationToken);
        var actions = await db.AdminAuditEntries.Where(e => e.OccurredUtc >= startUtc && e.OccurredUtc <= now)
            .GroupBy(e => e.OccurredUtc.AddHours(hours).Date)
            .Select(g => new { Day = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Day, x => x.Total, cancellationToken);

        return new AdminDashboardViewModel
        {
            CheckedUtc = now, Accounts = counts.Accounts, ActiveAccounts = counts.ActiveAccounts,
            PendingArtists = counts.PendingArtists, SubmittedArtists = counts.SubmittedArtists,
            Tracks = counts.Tracks, Releases = counts.Releases, Playlists = counts.Playlists,
            Folders = counts.Folders, Dedications = counts.Dedications, HeldTracks = counts.HeldTracks,
            OpenTrackReports = counts.OpenTrackReports, OpenDedicationReports = counts.OpenDedicationReports,
            PendingMediaRemovals = counts.PendingMediaRemovals,
            Week = Enumerable.Range(0, 7).Select(i => first.AddDays(i))
                .Select(day => new AdminActivityDay(day, signups.GetValueOrDefault(day), actions.GetValueOrDefault(day))).ToList(),
            Recent = await db.AdminAuditEntries.OrderByDescending(e => e.OccurredUtc).ThenByDescending(e => e.Id)
                .Take(5).Select(e => new AdminRecentAction(e.OccurredUtc, e.Action, e.TargetType, e.TargetId))
                .ToListAsync(cancellationToken)
        };
    }
}

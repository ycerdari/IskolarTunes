using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class AdminDashboardService(ApplicationDbContext db)
{
    public async Task<AdminDashboardViewModel> GetAsync(CancellationToken cancellationToken = default)
    {
        // Admin totals include archived records, just like the "Include archived" content view.
        // Pending applications use the same active-account eligibility as the review queue.
        return new AdminDashboardViewModel
        {
            Accounts = await db.Users.IgnoreQueryFilters().CountAsync(cancellationToken),
            ActiveAccounts = await db.Users.CountAsync(cancellationToken),
            PendingArtists = await db.ArtistProfiles.IgnoreQueryFilters()
                .CountAsync(profile => profile.Status == ArtistStatus.Pending
                    && profile.User.AdminSuspendedAt == null
                    && profile.User.AdminArchivedAt == null, cancellationToken),
            OpenTrackReports = await db.TakedownReports.IgnoreQueryFilters()
                .CountAsync(report => report.Status == ModerationReportStatus.Open, cancellationToken),
            OpenDedicationReports = await db.DedicationReports.IgnoreQueryFilters()
                .CountAsync(report => report.Status == ModerationReportStatus.Open, cancellationToken),
            Tracks = await db.Tracks.IgnoreQueryFilters().CountAsync(t => t.OwnerDeletedAt == null, cancellationToken),
            Releases = await db.Releases.IgnoreQueryFilters().CountAsync(cancellationToken),
            Playlists = await db.Playlists.IgnoreQueryFilters().CountAsync(cancellationToken),
            Folders = await db.Folders.IgnoreQueryFilters().CountAsync(cancellationToken),
            Dedications = await db.Dedications.IgnoreQueryFilters().CountAsync(cancellationToken)
        };
    }
}

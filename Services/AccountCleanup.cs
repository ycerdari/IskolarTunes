using IskolarTunes.Data;
using IskolarTunes.Models;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class AccountCleanup(ApplicationDbContext db, DedicationService dedications)
{
    // Called after confirmation inside the same transaction as Identity deletion.
    // Visibility filters hide archived rows but SQL still enforces their foreign keys.
    public async Task<bool> RemoveRelatedAsync(string owner)
    {
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("Account cleanup requires a transaction.");

        var tracks = db.Tracks.IgnoreQueryFilters().Where(t => t.UploaderId == owner);
        var releases = db.Releases.IgnoreQueryFilters().Where(r => r.OwnerId == owner);
        var profiles = db.ArtistProfiles.IgnoreQueryFilters().Where(p => p.UserId == owner);

        if (await db.TakedownReports.IgnoreQueryFilters().AnyAsync(r =>
            r.Status == ModerationReportStatus.Open && tracks.Any(t => t.Id == r.TrackId)))
            return false;

        var media = await tracks.Select(t => new TrackMediaRemoval
        {
            OwnerId = owner, AudioName = t.AudioFilePath, CoverName = t.CoverImagePath
        }).ToListAsync();
        db.TrackMediaRemovals.AddRange(media);
        await db.SaveChangesAsync();

        await db.FolderItems.IgnoreQueryFilters().Where(i =>
                tracks.Any(t => t.Id == i.TrackId) || releases.Any(r => r.Id == i.ReleaseId)
                || db.Folders.Any(f => f.Id == i.FolderId && f.OwnerId == owner)
                || db.Playlists.Any(p => p.Id == i.PlaylistId && p.OwnerId == owner))
            .ExecuteDeleteAsync();
        await db.LibrarySavedReleases.IgnoreQueryFilters().Where(s => releases.Any(r => r.Id == s.ReleaseId)).ExecuteDeleteAsync();
        await db.Follows.IgnoreQueryFilters().Where(f => profiles.Any(p => p.Id == f.ArtistProfileId)).ExecuteDeleteAsync();
        await db.LibrarySavedArtists.IgnoreQueryFilters().Where(s => profiles.Any(p => p.Id == s.ArtistProfileId)).ExecuteDeleteAsync();
        await db.TrackLikes.IgnoreQueryFilters().Where(l => l.UserId == owner).ExecuteDeleteAsync();
        await db.TrackPlays.IgnoreQueryFilters().Where(p => p.UserId == owner).ExecuteDeleteAsync();
        await dedications.HideForUserTracksAsync(owner);
        await tracks.ExecuteDeleteAsync();
        await releases.ExecuteDeleteAsync();

        await db.PlaylistGuests.IgnoreQueryFilters().Where(g => g.UserId == owner).ExecuteDeleteAsync();
        await db.CollaborationApplications.IgnoreQueryFilters().Where(a => a.ApplicantId == owner).ExecuteDeleteAsync();
        await db.DedicationPreferences.Where(p => p.SenderId == owner || p.ViewerId == owner).ExecuteDeleteAsync();
        await db.Dedications.IgnoreQueryFilters().Where(d => d.RecipientUserId == owner)
            .ExecuteUpdateAsync(set => set.SetProperty(d => d.RecipientUserId, (string?)null));
        return true;
    }
}

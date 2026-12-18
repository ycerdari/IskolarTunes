using System.Data;
using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class TrackRecovery(ApplicationDbContext db, TimeProvider clock, DedicationService dedications)
{
    public const int MinimumDays = 30;
    public DateTime Now => clock.GetUtcNow().UtcDateTime;

    // Ignore only for explicitly scoped recovery. Never return other owners'
    // tracks, administrator archives, suspended accounts or active takedowns.
    public IQueryable<Track> Trash(string owner) => db.Tracks.IgnoreQueryFilters()
        .Where(t => t.UploaderId == owner && t.OwnerDeletedAt != null && t.AdminDeletedAt == null
            && t.ActiveTakedownReportId == null && t.Uploader != null
            && t.Uploader.AdminSuspendedAt == null && t.Uploader.AdminArchivedAt == null
            && (t.Release == null || t.Release.AdminDeletedAt == null));

    public async Task<bool> MoveAsync(string owner, int id)
    {
        var track = await db.Tracks.SingleOrDefaultAsync(t => t.Id == id && t.UploaderId == owner);
        if (track == null) return false;
        track.OwnerDeletedAt = Now;
        track.Visibility = TrackVisibility.Draft;
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> RestoreAsync(string owner, int id, long version)
    {
        var track = await Trash(owner).SingleOrDefaultAsync(t => t.Id == id);
        if (track?.OwnerDeletedAt?.Ticks != version) return false;
        track.OwnerDeletedAt = null;
        track.Visibility = TrackVisibility.Draft;
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> PermanentlyDeleteAsync(string owner, int id, long version, string? confirmation)
    {
        if (confirmation != $"DELETE {id}") return false;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var track = await Trash(owner).SingleOrDefaultAsync(t => t.Id == id);
        if (track?.OwnerDeletedAt is not DateTime removed || removed.Ticks != version ||
            removed > Now.AddDays(-MinimumDays) ||
            await db.TakedownReports.IgnoreQueryFilters().AnyAsync(r => r.TrackId == id && r.Status == ModerationReportStatus.Open))
            return false;

        await dedications.HideForTrackAsync(id);
        await db.FolderItems.IgnoreQueryFilters().Where(i => i.TrackId == id).ExecuteDeleteAsync();
        db.TrackMediaRemovals.Add(new TrackMediaRemoval
        {
            OwnerId = owner, AudioName = track.AudioFilePath, CoverName = track.CoverImagePath
        });
        db.Tracks.Remove(track);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return true;
    }

    // Called only after commit. Unique GUID filenames are never reused by uploads.
    // A crash or a locked file leaves the work item in SQL for another attempt.
    public async Task<bool> CleanAsync(string owner, string root, ILogger log)
    {
        var jobs = await db.TrackMediaRemovals.Where(j => j.OwnerId == owner).OrderBy(j => j.Id).Take(25).ToListAsync();
        foreach (var job in jobs)
        {
            try
            {
                var all = db.Tracks.IgnoreQueryFilters();
                if (GeneratedName(job.AudioName) && !await all.AnyAsync(t => t.AudioFilePath == job.AudioName))
                {
                    File.Delete(Path.Combine(root, "audio", job.AudioName));
                    try { File.Delete(Path.Combine(root, "variants", AudioVariants.Name(job.AudioName))); }
                    catch (DirectoryNotFoundException) { /* Optional encoding is disabled. */ }
                }
                if (job.CoverName is { } cover && GeneratedName(cover) && !await all.AnyAsync(t => t.CoverImagePath == cover))
                    File.Delete(Path.Combine(root, "covers", cover));
                await db.TrackMediaRemovals.Where(j => j.Id == job.Id && j.OwnerId == owner).ExecuteDeleteAsync();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.LogWarning(ex, "Track media cleanup {JobId} will need another attempt.", job.Id);
            }
        }
        return !await db.TrackMediaRemovals.AnyAsync(j => j.OwnerId == owner);
    }

    public static bool GeneratedName(string name) =>
        name.Length is >= 34 and <= 42 && name[32] == '.' &&
        Guid.TryParseExact(name[..32], "N", out _) && name[33..].All(char.IsAsciiLetterOrDigit);
}

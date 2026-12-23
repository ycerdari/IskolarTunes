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
        var pending = db.TrackMediaRemovals.Where(j => j.OwnerId == owner);
        var jobs = await pending.AsNoTracking().OrderBy(j => j.Id).Take(25).ToListAsync();
        await CleanBatchAsync(db, jobs, root, log);
        return !await pending.AnyAsync();
    }

    // A deleted owner cannot retry from Trash. Resume interrupted jobs at the next
    // normal database initialization without starting a separate database poll.
    public static async Task CleanDeletedAccountsAsync(ApplicationDbContext db, string root,
        ILogger log, string? owner = null, CancellationToken ct = default)
    {
        try
        {
            var lastId = 0;
            var pending = db.TrackMediaRemovals.AsNoTracking()
                .Where(j => !db.Users.IgnoreQueryFilters().Any(u => u.Id == j.OwnerId));
            if (owner != null) pending = pending.Where(j => j.OwnerId == owner);
            while (true)
            {
                var jobs = await pending.Where(j => j.Id > lastId).OrderBy(j => j.Id).Take(25).ToListAsync(ct);
                if (jobs.Count == 0) break;
                await CleanBatchAsync(db, jobs, root, log, ct);
                lastId = jobs[^1].Id;
                if (jobs.Count < 25) break;
            }
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException or TimeoutException)
        {
            log.LogWarning(ex, "Account deletion committed. Pending media cleanup will be retried.");
        }
    }

    private static async Task CleanBatchAsync(ApplicationDbContext db, List<TrackMediaRemoval> jobs,
        string root, ILogger log, CancellationToken ct = default)
    {
        foreach (var job in jobs)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                var all = db.Tracks.IgnoreQueryFilters();
                if (GeneratedName(job.AudioName) && !await all.AnyAsync(t => t.AudioFilePath == job.AudioName))
                {
                    DeleteIfPresent(root, "audio", job.AudioName);
                    DeleteIfPresent(root, "variants", AudioVariants.Name(job.AudioName));
                }
                if (job.CoverName is { } cover && GeneratedName(cover) && !await all.AnyAsync(t => t.CoverImagePath == cover))
                    DeleteIfPresent(root, "covers", cover);
                await db.TrackMediaRemovals.Where(j => j.Id == job.Id && j.OwnerId == job.OwnerId).ExecuteDeleteAsync(ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.LogWarning(ex, "Track media cleanup {JobId} will need another attempt.", job.Id);
            }
        }
    }

    private static void DeleteIfPresent(string root, string folder, string name)
    {
        try { File.Delete(Path.Combine(root, folder, name)); }
        catch (DirectoryNotFoundException) { /* Already gone, or optional encoding is disabled. */ }
    }

    public static bool GeneratedName(string name) =>
        name.Length is >= 34 and <= 42 && name[32] == '.' &&
        Guid.TryParseExact(name[..32], "N", out _) && name[33..].All(char.IsAsciiLetterOrDigit);
}

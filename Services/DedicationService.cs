using System.Data;
using System.Text.RegularExpressions;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record DedicationOperationResult(bool Ok, string? Message, int? Id, int StatusCode)
{
    public static DedicationOperationResult Fail(string message, int statusCode = StatusCodes.Status400BadRequest) =>
        new(false, message, null, statusCode);

    public static DedicationOperationResult Success(int id, string message = "") =>
        new(true, message, id, StatusCodes.Status200OK);
}

public class DedicationService
{
    private const string DefaultReportReason = "Not specified";

    // TODO(decision): replace with the team's own list (roadmap section 9, item 3).
    private static readonly Regex BlockedWordPattern = new(
        @"\b(?:spam|scam)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex LinkPattern = new(
    @"https?://|www\.|\b[a-z0-9-]+\.(?:com|net|org|edu|gov|ph|io|me|ly|gg|xyz|co|app|dev|tv|info|biz)\b",
    RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly ApplicationDbContext _db;

    private readonly NotificationService _notifications;
    public DedicationService(ApplicationDbContext db, NotificationService notifications)
    {
        _db = db;
        _notifications = notifications;
    }

    public async Task<IReadOnlyList<DedicationNoteViewModel>> GetWallAsync(int take = 6)
    {
        take = Math.Clamp(take, 1, 60);

        return await _db.Dedications.AsNoTracking()
            .Where(d => !d.IsHidden && d.TrackId != null && d.Track != null
                && d.Track.Visibility == TrackVisibility.Public
                && d.Track.Uploader!.ArtistProfile != null
                && d.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved
                && !_db.UserSettings.Any(setting => setting.UserId == d.Track.UploaderId
                    && setting.Key == "allowded" && setting.Value == "0"))
            .OrderByDescending(d => d.CreatedAt)
            .ThenByDescending(d => d.Id)
            .Take(take)
            .Select(d => new DedicationNoteViewModel
            {
                Id = d.Id,
                ToName = d.ToName,
                Message = d.Message,
                FromDisplay = d.FromName,
                TrackTitle = d.Track!.Title,
                RotationDeg = Rotation(d.Id)
            })
            .ToListAsync();
    }

    public async Task<DedicationDetailsViewModel?> GetDetailsAsync(int id)
    {
        return await _db.Dedications.AsNoTracking()
            .Where(d => d.Id == id && !d.IsHidden && d.TrackId != null
                && d.Track != null && d.Track.Visibility == TrackVisibility.Public
                && d.Track.Uploader!.ArtistProfile != null
                && d.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved
                && !_db.UserSettings.Any(setting => setting.UserId == d.Track.UploaderId
                    && setting.Key == "allowded" && setting.Value == "0"))
            .Select(d => new DedicationDetailsViewModel
            {
                Id = d.Id,
                ToName = d.ToName,
                Message = d.Message,
                FromDisplay = d.FromName,
                TrackId = d.TrackId!.Value,
                TrackTitle = d.Track!.Title,
                College = d.Track.College,
                DurationSeconds = d.Track.DurationSeconds,
                TrackArtist = d.Track.Uploader!.ArtistProfile!.StageName
            })
            .FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<DedicationTrackOption>> GetComposeOptionsAsync(bool allowExplicit = true)
    {
        return await _db.Tracks.AsNoTracking().PublicTracks(allowExplicit)
            .Where(track => !_db.UserSettings.Any(setting => setting.UserId == track.UploaderId
                && setting.Key == "allowded" && setting.Value == "0"))
            .OrderBy(t => t.Title)
            .ThenBy(t => t.Id)
            .Take(60)
            .Select(t => new DedicationTrackOption
            {
                Id = t.Id,
                Title = t.Title,
                ArtistName = t.Uploader!.ArtistProfile!.StageName
            })
            .ToListAsync();
    }

    public async Task<DedicationOperationResult> CreateAsync(
        string posterUserId, string? toName, int trackId, string? message, string? fromName, bool anonymous)
    {
        toName = (toName ?? string.Empty).Trim();
        message = (message ?? string.Empty).Trim();
        fromName = string.IsNullOrWhiteSpace(fromName) ? null : fromName.Trim();

        if (toName.Length == 0 || message.Length == 0)
            return DedicationOperationResult.Fail("Add who it's for and a message first.");

        if (toName.Length > 40 || message.Length > 140 || (fromName != null && fromName.Length > 40))
            return DedicationOperationResult.Fail("Too long.");

        // The serializable transaction protects the track check and hourly limit through insert.
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var allowExplicit = !await _db.UserSettings.AnyAsync(s =>
            s.UserId == posterUserId && s.Key == "expl" && s.Value == "0");
        var trackExists = await _db.Tracks.PublicTracks(allowExplicit).AnyAsync(t => t.Id == trackId);
        if (!trackExists)
            return DedicationOperationResult.Fail("Choose a song to dedicate.", StatusCodes.Status404NotFound);

        var acceptsDedications = await _db.Tracks.PublicTracks(allowExplicit).AnyAsync(track => track.Id == trackId
            && !_db.UserSettings.Any(setting => setting.UserId == track.UploaderId
                && setting.Key == "allowded" && setting.Value == "0"));
        if (!acceptsDedications)
            return DedicationOperationResult.Fail("This artist does not accept dedications on this track.", StatusCodes.Status403Forbidden);

        var since = DateTime.UtcNow.AddHours(-1);
        var recentCount = await _db.Dedications
            .CountAsync(d => d.FromUserId == posterUserId && d.CreatedAt >= since);
        if (recentCount >= 5)
            return DedicationOperationResult.Fail("Please wait before posting again.", StatusCodes.Status429TooManyRequests);

        if (LinkPattern.IsMatch(message) || BlockedWordPattern.IsMatch(message))
            return DedicationOperationResult.Fail("Please rephrase your message.");

        if (!await _notifications.CanReceiveDedicationAsync(toName))
            return DedicationOperationResult.Fail("This dedication could not be sent.");

        var dedication = new Dedication
        {
            FromUserId = posterUserId,
            FromName = anonymous ? "Anonymous" : fromName ?? "A fellow iskolar",
            IsAnonymous = anonymous,
            ToName = toName,
            TrackId = trackId,
            Message = message,
            CreatedAt = DateTime.UtcNow
        };

        _db.Dedications.Add(dedication);
        await _db.SaveChangesAsync();
        await _notifications.AddDedicationAsync(dedication);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return DedicationOperationResult.Success(dedication.Id);
    }

    public async Task<DedicationOperationResult> ReportAsync(int dedicationId, string reporterUserId, string? reason)
    {
        if (dedicationId <= 0)
            return DedicationOperationResult.Fail("Dedication not found.", StatusCodes.Status404NotFound);

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? DefaultReportReason : reason.Trim();
        if (normalizedReason.Length > 300)
            return DedicationOperationResult.Fail("Reason is too long.");

        var isVisible = await _db.Dedications.AnyAsync(d =>
            d.Id == dedicationId && !d.IsHidden && d.TrackId != null
            && d.Track != null && d.Track.Visibility == TrackVisibility.Public
            && d.Track.Uploader!.ArtistProfile != null
            && d.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved
            && !_db.UserSettings.Any(setting => setting.UserId == d.Track.UploaderId
                && setting.Key == "allowded" && setting.Value == "0"));
        if (!isVisible)
            return DedicationOperationResult.Fail("Dedication not found.", StatusCodes.Status404NotFound);

        var existingReportId = await _db.DedicationReports
    .Where(r => r.DedicationId == dedicationId
        && r.ReporterUserId == reporterUserId
        && r.Status == ModerationReportStatus.Open)
    .Select(r => (int?)r.Id)
    .FirstOrDefaultAsync();
        if (existingReportId is int existingId)
            return DedicationOperationResult.Success(existingId, "You already reported this note. We are reviewing it.");

        var report = new DedicationReport
        {
            DedicationId = dedicationId,
            ReporterUserId = reporterUserId,
            Reason = normalizedReason,
            CreatedAt = DateTime.UtcNow
        };
        _db.DedicationReports.Add(report);
        await _db.SaveChangesAsync();
        return DedicationOperationResult.Success(report.Id, "Thanks, we received your report.");
    }

    // Hides and detaches notes before track deletion; caller keeps both updates in one transaction.
    public Task<int> HideForTrackAsync(int trackId) =>
        _db.Dedications.Where(d => d.TrackId == trackId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.IsHidden, true)
                .SetProperty(d => d.TrackId, (int?)null));

    public Task<int> HideForUserTracksAsync(string userId) =>
        _db.Dedications
            .Where(d => d.Track != null && d.Track.UploaderId == userId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.IsHidden, true)
                .SetProperty(d => d.TrackId, (int?)null));

    private static double Rotation(int id) => ((id * 37) % 31 - 15) / 10.0;
}

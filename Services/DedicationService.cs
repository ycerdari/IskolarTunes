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
    private static readonly HashSet<string> Templates = new(StringComparer.Ordinal) { "notebook", "torn", "sticky", "tag", "label", "grid" };
    private static readonly HashSet<string> Colors = new(StringComparer.Ordinal) { "cream", "pink", "blue", "sage", "yellow", "lilac" };
    private static readonly HashSet<string> Fonts = new(StringComparer.Ordinal) { "diary", "notebook", "script", "marker", "typewriter" };
    private static readonly HashSet<string> Stickers = new(StringComparer.Ordinal) { "heart", "star", "sparkle", "music", "flower", "coffee", "none" };
    private static readonly HashSet<string> PrivacyOptions = new(StringComparer.Ordinal) { "Public", "Unlisted", "Private" };
    private static string Pick(string? value, HashSet<string> allowed, string fallback) =>
        value is not null && allowed.Contains(value) ? value : fallback;
    // A vinyl sticker carries only two pigment colors and numeric preset IDs.
    public static bool IsPressing(string? value) => value is { Length: 18 } &&
        Regex.IsMatch(value, @"\Av1[01][0-9][0-4][0-9a-f][0-9a-f]{12}\z");

    private static string StickerFor(string? value) =>
        IsPressing(value) ? value! : Pick(value, Stickers, "heart");

    private IQueryable<Dedication> Visible() =>
        _db.Dedications.AsNoTracking()
            .Where(d => d.OwnerDeletedAt == null && !d.IsArchived && !d.IsHidden
                && d.TrackId != null && d.Track != null
                && d.Track.Visibility == TrackVisibility.Public
                && d.Track.Uploader!.ArtistProfile != null
                && d.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved
                && !_db.UserSettings.Any(setting => setting.UserId == d.Track.UploaderId
                    && setting.Key == "allowded" && setting.Value == "0"));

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

    public async Task<IReadOnlyList<DedicationNoteViewModel>> GetWallAsync(
        string? viewerId = null, string filter = "for-you", string? search = null, string sort = "recent", int take = 42)
    {
        take = Math.Clamp(take, 1, 60);
        var notes = Visible();
        if (filter == "mine" || filter == "archived")
        {
            if (viewerId == null) return Array.Empty<DedicationNoteViewModel>();
            notes = _db.Dedications.AsNoTracking().Where(d => d.FromUserId == viewerId && d.OwnerDeletedAt == null
                && d.IsArchived == (filter == "archived"));
        }
        else
        {
            notes = notes.Where(d => d.Privacy == "Public" || d.Privacy == null
                || (filter == "for-you" && viewerId != null && d.FromUserId == viewerId));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (term.Length > 80) term = term[..80];
            notes = notes.Where(d => d.ToName.Contains(term) || d.Message.Contains(term)
                || d.FromName.Contains(term) || (d.Track != null && d.Track.Title.Contains(term)));
        }

        notes = sort == "oldest"
            ? notes.OrderBy(d => d.CreatedAt).ThenBy(d => d.Id)
            : notes.OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id);

        var list = await notes.Take(take)
            .Select(d => new DedicationNoteViewModel
            {
                Id = d.Id, ToName = d.ToName, Message = d.Message,
                FromDisplay = d.FromName, FromUserId = d.FromUserId,
                TrackTitle = d.Track != null ? d.Track.Title : "Song unavailable",
                PaperTemplate = d.PaperTemplate, PaperColor = d.PaperColor,
                Handwriting = d.Handwriting, Sticker = d.Sticker,
                Privacy = d.Privacy, IsArchived = d.IsArchived
            }).ToListAsync();
        foreach (var note in list)
        {
            note.IsMine = viewerId != null && note.FromUserId == viewerId;
            note.RotationDeg = Rotation(note.Id);
        }
        return list;
    }

    public async Task<DedicationDetailsViewModel?> GetDetailsAsync(int id, string? viewerId = null, string? accessKey = null)
    {
        var notes = _db.Dedications.AsNoTracking().Where(d => d.Id == id && d.OwnerDeletedAt == null);
        if (viewerId == null)
            notes = notes.Where(d => !d.IsArchived && (d.Privacy == "Public" ||
                (d.Privacy == "Unlisted" && accessKey != null && d.ShareToken == accessKey)));
        else
            notes = notes.Where(d => d.FromUserId == viewerId || (!d.IsArchived && (d.Privacy == "Public" ||
                (d.Privacy == "Unlisted" && accessKey != null && d.ShareToken == accessKey))));

        var details = await notes.Select(d => new DedicationDetailsViewModel
        {
            Id = d.Id, ToName = d.ToName, Message = d.Message, FromDisplay = d.FromName,
            TrackId = d.TrackId ?? 0,
            TrackTitle = d.Track != null ? d.Track.Title : "Song unavailable",
            College = d.Track != null ? d.Track.College : null,
            DurationSeconds = d.Track != null ? d.Track.DurationSeconds : 0,
            TrackArtist = d.Track != null && d.Track.Uploader != null && d.Track.Uploader.ArtistProfile != null
                ? d.Track.Uploader.ArtistProfile.StageName : "",
            PaperTemplate = d.PaperTemplate, PaperColor = d.PaperColor,
            Handwriting = d.Handwriting, Sticker = d.Sticker, Privacy = d.Privacy,
            IsArchived = d.IsArchived, IsMine = d.FromUserId == viewerId && viewerId != null,
            ShareToken = d.ShareToken
        }).FirstOrDefaultAsync();
        if (details == null) return null;
        if (!details.IsMine && !await Visible().AnyAsync(d => d.Id == id && (d.Privacy == "Public" ||
            (d.Privacy == "Unlisted" && accessKey != null && d.ShareToken == accessKey)))) return null;
        return details;
    }

    public async Task<DedicationComposeViewModel?> GetEditComposeAsync(int id, string userId)
    {
        var note = await _db.Dedications.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == id && d.FromUserId == userId && d.OwnerDeletedAt == null);
        if (note == null) return null;
        return new DedicationComposeViewModel
        {
            EditingId = note.Id, ToName = note.ToName, Message = note.Message,
            TrackId = note.TrackId, FromName = note.IsAnonymous ? "" : note.FromName,
            IsAnonymous = note.IsAnonymous, AnonymousByDefault = note.IsAnonymous,
            PaperTemplate = note.PaperTemplate, PaperColor = note.PaperColor,
            Handwriting = note.Handwriting, Sticker = note.Sticker, Privacy = note.Privacy,
            Tracks = (await GetComposeOptionsAsync()).ToList()
        };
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
        string posterUserId, string? toName, int trackId, string? message, string? fromName, bool anonymous,
        string? paperTemplate = null, string? paperColor = null, string? handwriting = null,
        string? sticker = null, string? privacy = null)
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
        // Deleted or moderated posts still count toward the hourly posting limit.
        var recentCount = await _db.Dedications.IgnoreQueryFilters()
            .CountAsync(d => d.FromUserId == posterUserId && d.CreatedAt >= since);
        if (recentCount >= 5)
            return DedicationOperationResult.Fail("Please wait before posting again.", StatusCodes.Status429TooManyRequests);

        if (LinkPattern.IsMatch(message) || BlockedWordPattern.IsMatch(message))
            return DedicationOperationResult.Fail("Please rephrase your message.");

        var selectedPrivacy = Pick(privacy, PrivacyOptions, "Public");
        if (selectedPrivacy == "Public" && !await _notifications.CanReceiveDedicationAsync(toName))
            return DedicationOperationResult.Fail("This dedication could not be sent.");

        var dedication = new Dedication
        {
            FromUserId = posterUserId,
            FromName = anonymous ? "Anonymous" : fromName ?? "A fellow iskolar",
            IsAnonymous = anonymous,
            ToName = toName,
            TrackId = trackId,
            Message = message,
            PaperTemplate = Pick(paperTemplate, Templates, "notebook"),
            PaperColor = Pick(paperColor, Colors, "cream"),
            Handwriting = Pick(handwriting, Fonts, "diary"),
            Sticker = StickerFor(sticker),
            Privacy = selectedPrivacy,
            ShareToken = selectedPrivacy == "Unlisted" ? Guid.NewGuid().ToString("N") : null,
            CreatedAt = DateTime.UtcNow
        };

        _db.Dedications.Add(dedication);
        await _db.SaveChangesAsync();
        // Notes not on the public board remain private or link-only: no recipient alert.
        if (selectedPrivacy == "Public")
            await _notifications.AddDedicationAsync(dedication);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return DedicationOperationResult.Success(dedication.Id);
    }

    public async Task<DedicationOperationResult> UpdateAsync(int id, string userId, string? toName,
        int trackId, string? message, string? fromName, bool anonymous, string? paperTemplate,
        string? paperColor, string? handwriting, string? sticker, string? privacy)
    {
        var note = await _db.Dedications.FirstOrDefaultAsync(d =>
            d.Id == id && d.FromUserId == userId && d.OwnerDeletedAt == null);
        if (note == null) return DedicationOperationResult.Fail("Dedication not found.", 404);
        toName = (toName ?? "").Trim();
        message = (message ?? "").Trim();
        fromName = (fromName ?? "").Trim();
        if (toName.Length == 0 || message.Length == 0 || toName.Length > 40
            || message.Length > 140 || fromName.Length > 40)
            return DedicationOperationResult.Fail("Check the recipient and message length.");
        if (LinkPattern.IsMatch(message) || BlockedWordPattern.IsMatch(message))
            return DedicationOperationResult.Fail("Please rephrase your message.");
        if (Pick(privacy, PrivacyOptions, "Public") == "Public" &&
            !await _notifications.CanReceiveDedicationAsync(toName))
            return DedicationOperationResult.Fail("This dedication could not be sent.");
        var allowExplicit = !await _db.UserSettings.AnyAsync(s =>
            s.UserId == userId && s.Key == "expl" && s.Value == "0");
        var validTrack = await _db.Tracks.PublicTracks(allowExplicit)
            .AnyAsync(t => t.Id == trackId && !_db.UserSettings.Any(s =>
                s.UserId == t.UploaderId && s.Key == "allowded" && s.Value == "0"));
        if (!validTrack) return DedicationOperationResult.Fail("Choose an available song.", 400);
        note.ToName = toName;
        note.Message = message;
        note.TrackId = trackId;
        note.FromName = anonymous ? "Anonymous" : (fromName.Length == 0 ? "A fellow iskolar" : fromName);
        note.IsAnonymous = anonymous;
        note.PaperTemplate = Pick(paperTemplate, Templates, "notebook");
        note.PaperColor = Pick(paperColor, Colors, "cream");
        note.Handwriting = Pick(handwriting, Fonts, "diary");
        note.Sticker = StickerFor(sticker);
        note.Privacy = Pick(privacy, PrivacyOptions, "Public");
        note.ShareToken = note.Privacy == "Unlisted" ? note.ShareToken ?? Guid.NewGuid().ToString("N") : null;
        note.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return DedicationOperationResult.Success(id, "Dedication updated.");
    }

    public async Task<DedicationOperationResult> SetArchiveAsync(int id, string userId, bool archived)
    {
        var note = await _db.Dedications.FirstOrDefaultAsync(d =>
            d.Id == id && d.FromUserId == userId && d.OwnerDeletedAt == null);
        if (note == null) return DedicationOperationResult.Fail("Dedication not found.", 404);
        note.IsArchived = archived;
        note.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return DedicationOperationResult.Success(id, archived ? "Dedication archived." : "Dedication restored.");
    }

    public async Task<DedicationOperationResult> DeleteOwnAsync(int id, string userId)
    {
        var note = await _db.Dedications.FirstOrDefaultAsync(d =>
            d.Id == id && d.FromUserId == userId && d.OwnerDeletedAt == null);
        if (note == null) return DedicationOperationResult.Fail("Dedication not found.", 404);
        note.OwnerDeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return DedicationOperationResult.Success(id, "Dedication deleted.");
    }

    public async Task<DedicationOperationResult> ReportAsync(int dedicationId, string reporterUserId, string? reason, string? accessKey = null)
    {
        if (dedicationId <= 0)
            return DedicationOperationResult.Fail("Dedication not found.", StatusCodes.Status404NotFound);

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? DefaultReportReason : reason.Trim();
        if (normalizedReason.Length > 300)
            return DedicationOperationResult.Fail("Reason is too long.");

        var isVisible = await _db.Dedications.AnyAsync(d =>
            d.Id == dedicationId && d.OwnerDeletedAt == null && !d.IsArchived && (d.Privacy == "Public" || (d.Privacy == "Unlisted" && accessKey != null && d.ShareToken == accessKey)) && !d.IsHidden && d.TrackId != null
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
        _db.Dedications.IgnoreQueryFilters().Where(d => d.TrackId == trackId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.IsHidden, true)
                .SetProperty(d => d.TrackId, (int?)null));

    public Task<int> HideForUserTracksAsync(string userId) =>
        _db.Dedications.IgnoreQueryFilters()
            .Where(d => d.Track != null && d.Track.UploaderId == userId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.IsHidden, true)
                .SetProperty(d => d.TrackId, (int?)null));

    private static double Rotation(int id) => ((id * 37) % 31 - 15) / 10.0;
}

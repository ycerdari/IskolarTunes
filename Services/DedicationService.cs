using System.Data;
using System.Text;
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

    // Match whole words and phrases only. Keep the original spelling for accepted notes.
    private const RegexOptions TextOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
        | RegexOptions.NonBacktracking;
    private static readonly Regex BlockedWordPattern = new(
        @"\b(?:spam|scam|scammer|scamming|putang\s*ina|tangina|gago|gaga\s+ka|ulol|fuck|fucking|bitch|asshole)\b",
        TextOptions);
    private static readonly Regex LinkPattern = new(
        @"https?://|www\.|\b[a-z0-9-]+\.(?:com|net|org|edu|gov|ph|io|me|ly|gg|xyz|co|app|dev|tv|info|biz)\b",
        TextOptions);
    private static readonly Regex InvisibleFormatting = new(@"\p{Cf}", RegexOptions.NonBacktracking);

    private static bool RequiresRephrasing(string text)
    {
        text = InvisibleFormatting.Replace(text.Normalize(NormalizationForm.FormKC), "");
        return string.IsNullOrWhiteSpace(text) || LinkPattern.IsMatch(text) || BlockedWordPattern.IsMatch(text);
    }

    private readonly ApplicationDbContext _db;

    private readonly NotificationService _notifications;
    public DedicationService(ApplicationDbContext db, NotificationService notifications)
    {
        _db = db;
        _notifications = notifications;
    }

    public async Task<IReadOnlyList<DedicationNoteViewModel>> GetWallAsync(
        string? viewerId = null, string filter = "public", string? search = null, string sort = "recent", int take = 42, int offset = 0)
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
            notes = notes.Where(d => d.Privacy == "Public");
            if (filter == "for-you")
            {
                if (viewerId == null) return [];
                notes = notes.Where(d => d.RecipientUserId == viewerId);
            }
            if (viewerId != null)
                notes = notes.Where(d => !_db.DedicationPreferences.Any(p => p.ViewerId == viewerId && p.SenderId == d.FromUserId)
                    && (!d.Track!.IsExplicit || !_db.UserSettings.Any(u => u.UserId == viewerId && u.Key == "expl" && u.Value == "0")));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (term.Length > 80) term = term[..80];
            notes = notes.Where(d => d.ToName.Contains(term) || d.Message.Contains(term)
                || (!d.IsAnonymous && d.FromUser != null && (d.FromUser.PublicFields & ProfileField.FullName) != 0
                    && d.FromUser.FullName.Contains(term)) || (d.Track != null && d.Track.Title.Contains(term)));
        }

        notes = sort == "oldest"
            ? notes.OrderBy(d => d.CreatedAt).ThenBy(d => d.Id)
            : notes.OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id);

        var list = await notes.Skip(Math.Max(offset, 0)).Take(take)
            .Select(d => new DedicationNoteViewModel
            {
                Id = d.Id, ToName = d.ToName, Message = d.Message,
                FromDisplay = d.IsAnonymous ? "Anonymous" :
                d.FromUser != null && (d.FromUser.PublicFields & ProfileField.FullName) != 0 && d.FromUser.FullName != ""
                    ? d.FromUser.FullName : "A fellow iskolar", FromUserId = d.FromUserId,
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
            notes = notes.Where(d => d.FromUserId == viewerId || (!d.IsArchived
                && !_db.DedicationPreferences.Any(p => p.ViewerId == viewerId && p.SenderId == d.FromUserId && p.Blocked)
                && (!d.Track!.IsExplicit || !_db.UserSettings.Any(u => u.UserId == viewerId && u.Key == "expl" && u.Value == "0")) && (d.Privacy == "Public" ||
                (d.Privacy == "Unlisted" && accessKey != null && d.ShareToken == accessKey))));

        var details = await notes.Select(d => new DedicationDetailsViewModel
        {
            Id = d.Id, ToName = d.ToName, Message = d.Message, FromDisplay = d.IsAnonymous ? "Anonymous" :
                d.FromUser != null && (d.FromUser.PublicFields & ProfileField.FullName) != 0 && d.FromUser.FullName != ""
                    ? d.FromUser.FullName : "A fellow iskolar",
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
            Tracks = (await GetComposeOptionsAsync(!await _db.UserSettings.AnyAsync(u =>
                u.UserId == userId && u.Key == "expl" && u.Value == "0"), selectedId: note.TrackId)).ToList()
        };
    }

    public async Task<IReadOnlyList<SongChoice>> GetComposeOptionsAsync(bool allowExplicit = true,
        string? search = null, int page = 1, int? selectedId = null) =>
        await TrackPicker.PageAsync(TrackPicker.Eligible(_db, allowExplicit, "dedication"), search, page, selectedId);

    public async Task<DedicationOperationResult> CreateAsync(
        string posterUserId, string? toName, int trackId, string? message, string? fromName, bool anonymous,
        string? paperTemplate = null, string? paperColor = null, string? handwriting = null,
        string? sticker = null, string? privacy = null, string? recipientCode = null)
    {
        toName = (toName ?? string.Empty).Trim();
        message = (message ?? string.Empty).Trim();

        if (toName.Length == 0 || message.Length == 0)
            return DedicationOperationResult.Fail("Add who it's for and a message first.");

        if (toName.Length > 40 || message.Length > 140)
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

        if (RequiresRephrasing(toName) || RequiresRephrasing(message))
            return DedicationOperationResult.Fail("Please rephrase your message.");

        var selectedPrivacy = privacy ?? "Public";
        if (!PrivacyOptions.Contains(selectedPrivacy))
            return DedicationOperationResult.Fail("Choose a valid privacy option.");
        string? recipient = null;
        if (!string.IsNullOrWhiteSpace(recipientCode))
        {
            if (selectedPrivacy != "Public") return DedicationOperationResult.Fail("Remove the recipient code for private or link-only notes.");
            if (Guid.TryParseExact(recipientCode.Trim(), "N", out var code))
                recipient = await _db.Users.Where(u => u.DedicationCode == code).Select(u => u.Id).SingleOrDefaultAsync();
            if (recipient == null || !await _notifications.CanReceiveDedicationAsync(recipient, posterUserId))
                return DedicationOperationResult.Fail("This dedication could not be delivered. Check the recipient code.");
        }

        var dedication = new Dedication
        {
            FromUserId = posterUserId,
            RecipientUserId = recipient,
            FromName = await SignatureAsync(posterUserId, anonymous),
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

        if (toName.Length == 0 || message.Length == 0 || toName.Length > 40
            || message.Length > 140)
            return DedicationOperationResult.Fail("Check the recipient and message length.");
        if (RequiresRephrasing(toName) || RequiresRephrasing(message))
            return DedicationOperationResult.Fail("Please rephrase your message.");
        if (privacy == null || !PrivacyOptions.Contains(privacy))
            return DedicationOperationResult.Fail("Choose a valid privacy option.");
        if (privacy == "Public" && note.RecipientUserId is string recipient
            && !await _notifications.CanReceiveDedicationAsync(recipient, userId))
            return DedicationOperationResult.Fail("This dedication could not be updated.");
        var allowExplicit = !await _db.UserSettings.AnyAsync(s =>
            s.UserId == userId && s.Key == "expl" && s.Value == "0");
        var validTrack = await _db.Tracks.PublicTracks(allowExplicit)
            .AnyAsync(t => t.Id == trackId && !_db.UserSettings.Any(s =>
                s.UserId == t.UploaderId && s.Key == "allowded" && s.Value == "0"));
        if (!validTrack) return DedicationOperationResult.Fail("Choose an available song.", 400);
        if (privacy != "Public") note.RecipientUserId = null;
        note.ToName = toName;
        note.Message = message;
        note.TrackId = trackId;
        note.FromName = await SignatureAsync(userId, anonymous);
        note.IsAnonymous = anonymous;
        note.PaperTemplate = Pick(paperTemplate, Templates, "notebook");
        note.PaperColor = Pick(paperColor, Colors, "cream");
        note.Handwriting = Pick(handwriting, Fonts, "diary");
        note.Sticker = StickerFor(sticker);
        note.Privacy = privacy;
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

    private async Task<string> SignatureAsync(string userId, bool anonymous)
    {
        if (anonymous) return "Anonymous";
        var name = await _db.Users.Where(u => u.Id == userId && (u.PublicFields & ProfileField.FullName) != 0)
            .Select(u => u.FullName).SingleOrDefaultAsync();
        return string.IsNullOrWhiteSpace(name) || name.Length > 40 ? "A fellow iskolar" : name;
    }

    public Task<Guid> CodeAsync(string viewer) =>
        _db.Users.Where(u => u.Id == viewer).Select(u => u.DedicationCode).SingleAsync();

    public Task<List<DedicationControl>> ControlsAsync(string viewer) =>
        _db.DedicationPreferences.Where(p => p.ViewerId == viewer)
            .Select(p => new DedicationControl(p.Id, p.SourceNoteId, p.Blocked)).ToListAsync();

    public async Task<bool> SetControlAsync(string viewer, int id, string mode, string? key)
    {
        if (mode == "undo")
            return await _db.DedicationPreferences.Where(p => p.ViewerId == viewer && p.Id == id).ExecuteDeleteAsync() == 1;
        if (mode is not ("block" or "mute") || await GetDetailsAsync(id, viewer, key) == null) return false;
        var sender = await _db.Dedications.Where(d => d.Id == id).Select(d => d.FromUserId).SingleOrDefaultAsync();
        if (sender == null || sender == viewer) return false;
        var rule = await _db.DedicationPreferences.SingleOrDefaultAsync(p => p.ViewerId == viewer && p.SenderId == sender);
        if (rule == null)
        {
            rule = new DedicationPreference { ViewerId = viewer, SenderId = sender, SourceNoteId = id };
            _db.DedicationPreferences.Add(rule);
        }
        rule.Blocked = mode == "block";
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        { return false; }
        return true;
    }

    private static double Rotation(int id) => ((id * 37) % 31 - 15) / 10.0;
}

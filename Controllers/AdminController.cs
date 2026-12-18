using System.Data;
using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize(Roles = RoleNames.Admin)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("admin")]
public sealed class AdminController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly AdminManagementService _management;
    private readonly AdminContentService _content;
    private readonly AdminAccountTransferService _transfers;
    private readonly NotificationService _notifications;

    public AdminController(
        ApplicationDbContext db,
        AdminManagementService management,
        AdminContentService content,
        AdminAccountTransferService transfers,
        NotificationService notifications)
    {
        _db = db;
        _management = management;
        _content = content;
        _transfers = transfers;
        _notifications = notifications;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index([FromServices] AdminDashboardService dashboard, CancellationToken cancellationToken)
    {
        return View(await dashboard.GetAsync(cancellationToken));
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit(string? search, int pageNumber = 1, CancellationToken cancellationToken = default, int days = 0)
    {
        const int pageSize = 40;
        search = search?.Trim();
        if (search?.Length > 300) return BadRequest();
        var query = _db.AdminAuditEntries.AsNoTracking();
        if (days is 1 or 7 or 30)
        {
            var start = TimeHelper.ToManila(DateTime.UtcNow).Date.AddDays(1 - days) - TimeHelper.ManilaOffset;
            query = query.Where(e => e.OccurredUtc >= start);
            ViewData["Days"] = days;
        }
        if (!string.IsNullOrEmpty(search))
            query = query.Where(e => e.Action.Contains(search) || e.ActorId.Contains(search)
                || e.TargetType.Contains(search) || e.TargetId.Contains(search)
                || (e.RelatedId != null && e.RelatedId.Contains(search))
                || (e.Reason != null && e.Reason.Contains(search)));
        pageNumber = Math.Clamp(pageNumber, 1, 1000000);
        var rows = await query.OrderByDescending(e => e.OccurredUtc).ThenByDescending(e => e.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize + 1).ToListAsync(cancellationToken);
        ViewData["Search"] = search;
        ViewData["PageNumber"] = pageNumber;
        ViewData["More"] = rows.Count > pageSize;
        return View(rows.Take(pageSize).ToList());
    }

    [HttpGet("users")]
    public async Task<IActionResult> Users(string? search, CancellationToken cancellationToken, int pageNumber = 1,
        string? status = null, string? role = null, string? sourceSearch = null, string? destinationSearch = null,
        int sourcePage = 1, int destinationPage = 1)
    {
        if (search?.Length > 256 || sourceSearch?.Length > 256 || destinationSearch?.Length > 256) return BadRequest();
        return View(await _management.GetUsersAsync(search, cancellationToken, pageNumber, status, role,
            sourceSearch, destinationSearch, sourcePage, destinationPage));
    }

    [HttpPost("users/update"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateUser(AdminUserUpdateViewModel input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "The account changes were invalid.";
            return BackToList(nameof(Users), new { search = input.Search });
        }

        var actingAdminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actingAdminId)) return Challenge();

        var error = await _management.UpdateUserAsync(input, actingAdminId, cancellationToken);
        TempData[error == null ? "Success" : "Error"] = error ?? "Account changes saved.";
        return BackToList(nameof(Users), new { search = input.Search });
    }

    [HttpPost("users/transfer"), ValidateAntiForgeryToken]
    public async Task<IActionResult> TransferAccount(AdminAccountTransferViewModel input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Choose a source and destination account.";
            return BackToList(nameof(Users));
        }

        var initiatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(initiatedBy)) return Challenge();
        var error = await _transfers.TransferAsync(input, initiatedBy, cancellationToken);
        TempData[error == null ? "Success" : "Error"] = error ?? "Account content and history transferred.";
        return BackToList(nameof(Users));
    }

    [HttpGet("content")]
    public async Task<IActionResult> Content(string? type, bool includeDeleted, string? search, CancellationToken cancellationToken,
        int pageNumber = 1)
    {
        if (search?.Length > 256) return BadRequest();
        return View(await _content.GetContentAsync(type, includeDeleted, search, cancellationToken, pageNumber));
    }

    [HttpPost("content/update"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateContent(AdminContentEditViewModel input, CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        var error = ModelState.IsValid
            ? await _content.UpdateAsync(input, actor, cancellationToken)
            : "The content changes were invalid.";
        TempData[error == null ? "Success" : "Error"] = error ?? "Content changes saved.";
        return BackToList(nameof(Content), new { type = input.Type });
    }

    [HttpPost("content/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteContent(string? type, int id, string? auditReason, CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (auditReason?.Length > 300) return BadRequest();
        var error = await _content.SetDeletedAsync(type, id, true, actor, auditReason, cancellationToken);
        TempData[error == null ? "Success" : "Error"] = error ?? "Content archived. It can be restored by an admin.";
        return BackToList(nameof(Content), new { type });
    }

    [HttpPost("content/restore"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreContent(string? type, int id, string? auditReason, CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (auditReason?.Length > 300) return BadRequest();
        var error = await _content.SetDeletedAsync(type, id, false, actor, auditReason, cancellationToken);
        TempData[error == null ? "Success" : "Error"] = error ?? "Content restored.";
        return BackToList(nameof(Content), new { type, includeDeleted = true });
    }

    [HttpGet("artists")]
    public async Task<IActionResult> Artists(string? search = null, string? status = null, int pageNumber = 1, CancellationToken cancellationToken = default)
    {
        const int limit = 20;
        pageNumber = Math.Clamp(pageNumber, 1, 1000000);
        search = search?.Trim();
        if (search?.Length > 256) return BadRequest();
        var query = _db.ArtistProfiles.AsNoTracking().IgnoreQueryFilters()
            .Where(profile => profile.Status == ArtistStatus.Pending
                && profile.User.AdminSuspendedAt == null
                && profile.User.AdminArchivedAt == null);
        if (!string.IsNullOrEmpty(search))
            query = query.Where(p => p.StageName.Contains(search) || (p.User.Email != null && p.User.Email.Contains(search))
                || (p.User.College != null && p.User.College.Contains(search)));
        query = status switch
        {
            "submitted" => query.Where(p => p.User.EmailConfirmed && p.SubmissionId != null),
            "unconfirmed" => query.Where(p => !p.User.EmailConfirmed),
            "incomplete" => query.Where(p => p.User.EmailConfirmed && p.SubmissionId == null),
            _ => query
        };
        var artists = await query
            .OrderByDescending(profile => profile.User.EmailConfirmed && profile.SubmissionId != null)
            .ThenBy(profile => profile.SubmittedAt ?? profile.CreatedAt)
            .ThenBy(profile => profile.Id)
            .Skip((pageNumber - 1) * limit).Take(limit + 1)
            .Select(profile => new PendingArtistViewModel
            {
                ProfileId = profile.Id,
                UserId = profile.UserId,
                StageName = profile.StageName,
                Email = profile.User.Email,
                College = profile.User.College,
                CreatedAt = profile.SubmittedAt ?? profile.CreatedAt,
                EmailConfirmed = profile.User.EmailConfirmed,
                SubmissionId = profile.SubmissionId,
                SampleUrl = profile.SampleUrl,
                Contribution = profile.Contribution
            })
            .ToListAsync(cancellationToken);

        return View(new AdminArtistsViewModel
        {
            Artists = artists.Take(limit).ToList(), PageNumber = pageNumber, HasMore = artists.Count > limit
        });
    }

    [HttpPost("approve"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, Guid? submissionId, bool sampleReviewed, string? reason = null)
    {
        if (!ModelState.IsValid || submissionId == null || !sampleReviewed || reason?.Length > 300)
            return BadRequest();
        var updated = await ReviewArtistAsync(id, submissionId, ArtistStatus.Approved, null, reason);

        TempData[updated == 1 ? "Success" : "Error"] = updated == 1
            ? "Artist approved. They can now publish tracks."
            : "This application changed or is not eligible. Check the current review queue.";
        return BackToList(nameof(Artists));
    }

    [HttpPost("reject"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, Guid? submissionId, string? reason)
    {
        if (!ModelState.IsValid) return BadRequest();
        var note = reason?.Trim();
        if (string.IsNullOrWhiteSpace(note) || note.Length > 300)
        {
            TempData["Error"] = "Enter a rejection reason up to 300 characters.";
            return BackToList(nameof(Artists));
        }

        var updated = await ReviewArtistAsync(id, submissionId, ArtistStatus.Rejected, note);

        TempData[updated == 1 ? "Success" : "Error"] = updated == 1
            ? "Artist application rejected."
            : "This application changed or is not eligible. Check the current review queue.";
        return BackToList(nameof(Artists));
    }

    private async Task<int> ReviewArtistAsync(int id, Guid? submissionId, ArtistStatus status, string? note, string? auditReason = null)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return 0;
        var approved = status == ArtistStatus.Approved;
        var pending = _db.ArtistProfiles
            .Where(p => p.Id == id && p.UserId != actor && p.Status == ArtistStatus.Pending
                && p.SubmissionId == submissionId);

        await using var transaction = await _db.Database.BeginTransactionAsync();
        var entry = await pending.Select(p => new PendingArtistViewModel
        {
            UserId = p.UserId, SubmissionId = p.SubmissionId,
            SampleUrl = p.SampleUrl, Contribution = p.Contribution
        }).SingleOrDefaultAsync();
        if (entry == null || (approved && !entry.HasEvidence)) return 0;

        // Recheck the submission and account state in the write, including after a concurrent review.
        if (approved)
            pending = pending.Where(p => p.User.EmailConfirmed && p.SubmittedAt != null);
        var reviewedAt = DateTime.UtcNow;
        var updated = await pending.ExecuteUpdateAsync(updates => updates
            .SetProperty(p => p.Status, status)
            .SetProperty(p => p.IsVerified, approved)
            .SetProperty(p => p.ReviewedById, actor)
            .SetProperty(p => p.ReviewedAt, reviewedAt)
            .SetProperty(p => p.ReviewNote, note));
        if (updated != 1) return 0;

        _db.RecordAdmin(actor, approved ? "Artist approved" : "Artist rejected",
            "Artist profile", id, auditReason ?? note, entry.UserId);
        await _notifications.AddArtistReviewAsync(entry.UserId, approved, note);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        return updated;
    }

    [HttpGet("reports")]
    public async Task<IActionResult> Reports(int trackPage = 1, int? trackId = null, int notePage = 1,
        string? search = null, string? status = null, string? queue = null, CancellationToken cancellationToken = default)
    {
        search = search?.Trim();
        if (search?.Length > 256) return BadRequest();
        var page = Math.Clamp(trackPage, 1, 1000000);
        notePage = Math.Clamp(notePage, 1, 1000000);
        if (trackId.HasValue || status == "held") queue = "tracks";
        ViewData["Queue"] = queue;
        ViewData["TrackPage"] = page;
        ViewData["NotePage"] = notePage;
        ViewData["FilterTrack"] = trackId;
        var allTracks = _db.TakedownReports.AsNoTracking().IgnoreQueryFilters();
        var reports = allTracks;
        var notes = _db.DedicationReports.AsNoTracking().IgnoreQueryFilters();
        if (trackId.HasValue) reports = reports.Where(r => r.TrackId == trackId);
        if (queue == "inquiries") reports = reports.Where(r => r.TrackId == null
            && (r.Reason.StartsWith("[Copyright inquiry]") || r.Reason.StartsWith("[Privacy inquiry]")));
        if (status == "held") reports = reports.Where(r => r.Track != null && r.Track.ActiveTakedownReportId == r.Id);
        if (status is "open" or "resolved")
        {
            var open = status == "open";
            reports = reports.Where(r => (r.Status == ModerationReportStatus.Open) == open);
            notes = notes.Where(r => (r.Status == ModerationReportStatus.Open) == open);
        }
        if (!string.IsNullOrEmpty(search))
        {
            var number = int.TryParse(search, out var id) ? id : -1;
            reports = reports.Where(r => r.Id == number || r.Reason.Contains(search)
                || (r.Track != null && r.Track.Title.Contains(search))
                || (r.Reporter != null && r.Reporter.FullName.Contains(search)));
            notes = notes.Where(r => r.Id == number || r.Reason.Contains(search)
                || (r.Dedication != null && r.Dedication.Message.Contains(search))
                || (r.Reporter != null && r.Reporter.FullName.Contains(search)));
        }

        List<TakedownReport> takedownReports = queue == "notes" ? [] : await reports
            .Include(r => r.Track).ThenInclude(t => t!.Uploader).ThenInclude(u => u!.ArtistProfile)
            .Include(r => r.Reporter)
            .OrderByDescending(r => r.Status == ModerationReportStatus.Open)
            .ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * 50).Take(51).ToListAsync(cancellationToken);
        ViewData["MoreTracks"] = takedownReports.Count > 50;
        if (takedownReports.Count > 50) takedownReports.RemoveAt(50);

        // A duplicate link must include past decisions even when only open cases are shown.
        var ids = takedownReports.Where(r => r.TrackId.HasValue).Select(r => r.TrackId!.Value).Distinct().ToArray();
        ViewData["ReportCounts"] = ids.Length == 0 ? new Dictionary<int, int>() : await allTracks
            .Where(r => r.TrackId.HasValue && ids.Contains(r.TrackId.Value))
            .GroupBy(r => r.TrackId!.Value).Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Count, cancellationToken);

        List<DedicationReport> dedicationReports = queue is "tracks" or "inquiries" ? [] : await notes
            .Include(r => r.Dedication).ThenInclude(d => d!.Track)
            .Include(r => r.Reporter)
            .OrderByDescending(r => r.Status == ModerationReportStatus.Open)
            .ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((notePage - 1) * 50).Take(51).ToListAsync(cancellationToken);
        ViewData["MoreNotes"] = dedicationReports.Count > 50;
        if (dedicationReports.Count > 50) dedicationReports.RemoveAt(50);

        return View(new AdminReportsViewModel
        {
            TakedownReports = takedownReports,
            DedicationReports = dedicationReports
        });
    }

    [HttpPost("resolvereport"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveReport(string? reportType, int id, string? resolution, string? note = null)
    {
        if (resolution is not ("take-down" or "dismiss"))
        {
            TempData["Error"] = "Choose a valid report action.";
            return BackToList(nameof(Reports));
        }

        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (note?.Length > 300) return BadRequest();
        var takeDown = resolution == "take-down";
        var status = takeDown ? ModerationReportStatus.ActionTaken : ModerationReportStatus.Dismissed;
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        if (reportType == "track")
        {
            var report = await _db.TakedownReports.IgnoreQueryFilters()
                .Include(item => item.Track)
                .SingleOrDefaultAsync(item => item.Id == id);
            if (report == null) return NotFound();
            if (report.Status != ModerationReportStatus.Open)
            {
                TempData["Error"] = "This report has already been resolved.";
                return BackToList(nameof(Reports));
            }
            if (takeDown && report.Track == null)
            {
                TempData["Error"] = "The reported track no longer exists; dismiss this report instead.";
                return BackToList(nameof(Reports));
            }

            note = note?.Trim();
            if (takeDown && (string.IsNullOrEmpty(note) || note.Length > 120))
            {
                TempData["Error"] = "Give the artist a reason in 1–120 characters.";
                return BackToList(nameof(Reports));
            }
            if (takeDown && report.Track!.ActiveTakedownReportId != null)
            {
                TempData["Error"] = "Already taken down. Review this report as a possible duplicate.";
                return BackToList(nameof(Reports));
            }
            if (takeDown)
            {
                report.Track!.ActiveTakedownReportId = report.Id;
                report.Track.Visibility = TrackVisibility.Draft;
                report.DecisionNote = note;
                NotifyOwner(report.Track, "Taken down", note!);
            }
            _db.RecordAdmin(actor, takeDown ? "Track taken down" : "Track report dismissed",
                "Track report", id, note, report.TrackId?.ToString());
            report.ResolvedById = actor;
            report.ResolvedAt = DateTime.UtcNow;
            report.Status = status;
        }
        else if (reportType == "dedication")
        {
            var report = await _db.DedicationReports.IgnoreQueryFilters()
                .Include(item => item.Dedication)
                    .ThenInclude(dedication => dedication!.Track)
                .SingleOrDefaultAsync(item => item.Id == id);
            if (report == null) return NotFound();
            if (report.Status != ModerationReportStatus.Open)
            {
                TempData["Error"] = "This report has already been resolved.";
                return BackToList(nameof(Reports));
            }
            if (takeDown && report.Dedication == null)
            {
                TempData["Error"] = "The dedication no longer exists; dismiss this report instead.";
                return BackToList(nameof(Reports));
            }
            if (takeDown) report.Dedication!.IsHidden = true;
            _db.RecordAdmin(actor, takeDown ? "Dedication hidden" : "Dedication report dismissed",
                "Dedication report", id, note, report.DedicationId.ToString());
            report.Status = status;
        }
        else
        {
            TempData["Error"] = "Choose a valid report type.";
            return BackToList(nameof(Reports));
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = !takeDown
            ? "The report was dismissed."
            : reportType == "dedication"
                ? "The dedication was hidden and the report marked as actioned."
                : "The track was taken down and the report marked as actioned.";
        return BackToList(nameof(Reports));
    }

    [HttpPost("restoretrack"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreTrack(int id, string? note)
    {
        var admin = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(admin)) return Forbid();
        note = note?.Trim();
        if (string.IsNullOrEmpty(note) || note.Length > 120)
        {
            TempData["Error"] = "Give a restoration reason in 1–120 characters.";
            return BackToList(nameof(Reports));
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var report = await _db.TakedownReports.IgnoreQueryFilters().Include(r => r.Track)
            .SingleOrDefaultAsync(r => r.Id == id);
        if (report?.Track is not { } track || report.Status != ModerationReportStatus.ActionTaken
            || track.ActiveTakedownReportId != id || report.RestoredAt != null) return NotFound();

        track.ActiveTakedownReportId = null;
        track.Visibility = TrackVisibility.Draft;
        report.RestoredAt = DateTime.UtcNow;
        report.RestoredById = admin;
        report.RestorationNote = note;
        _db.RecordAdmin(admin, "Track restored to drafts", "Track report", id, note, track.Id.ToString());
        NotifyOwner(track, "Restored to drafts", note);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = "Takedown lifted. The track remains a draft.";
        return BackToList(nameof(Reports));
    }

    private void NotifyOwner(Track track, string action, string note)
    {
        _db.Notifications.Add(new Notification
        {
            UserId = track.UploaderId, Type = NotificationType.TrackModeration,
            ActorName = "IskolarTunes moderation", Text = $"{action} • {track.Title} — {note}"
        });
    }

    private RedirectToActionResult BackToList(string action, object? defaults = null)
    {
        var values = new RouteValueDictionary(defaults);
        if (ControllerContext.HttpContext?.Request.HasFormContentType == true)
        {
            foreach (var key in AdminPager.Filters)
            {
                var value = Request.Form["filter." + key].ToString();
                if (value.Length is > 0 and <= 256) values[key] = value;
            }
        }
        return RedirectToAction(action, values);
    }
}

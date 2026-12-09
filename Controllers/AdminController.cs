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

    [HttpGet("users")]
    public async Task<IActionResult> Users(string? search, CancellationToken cancellationToken)
    {
        return View(await _management.GetUsersAsync(search, cancellationToken));
    }

    [HttpPost("users/update"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateUser(AdminUserUpdateViewModel input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "The account changes were invalid.";
            return RedirectToAction(nameof(Users), new { search = input.Search });
        }

        var actingAdminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actingAdminId)) return Challenge();

        var error = await _management.UpdateUserAsync(input, actingAdminId, cancellationToken);
        TempData[error == null ? "Success" : "Error"] = error ?? "Account changes saved.";
        return RedirectToAction(nameof(Users), new { search = input.Search });
    }

    [HttpPost("users/transfer"), ValidateAntiForgeryToken]
    public async Task<IActionResult> TransferAccount(AdminAccountTransferViewModel input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Choose a source and destination account.";
            return RedirectToAction(nameof(Users));
        }

        var initiatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(initiatedBy)) return Challenge();
        var error = await _transfers.TransferAsync(input, initiatedBy, cancellationToken);
        TempData[error == null ? "Success" : "Error"] = error ?? "Account content and history transferred.";
        return RedirectToAction(nameof(Users));
    }

    [HttpGet("content")]
    public async Task<IActionResult> Content(string? type, bool includeDeleted, string? search, CancellationToken cancellationToken)
    {
        return View(await _content.GetContentAsync(type, includeDeleted, search, cancellationToken));
    }

    [HttpPost("content/update"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateContent(AdminContentEditViewModel input, CancellationToken cancellationToken)
    {
        var error = ModelState.IsValid
            ? await _content.UpdateAsync(input, cancellationToken)
            : "The content changes were invalid.";
        TempData[error == null ? "Success" : "Error"] = error ?? "Content changes saved.";
        return RedirectToAction(nameof(Content), new { type = input.Type });
    }

    [HttpPost("content/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteContent(string? type, int id, CancellationToken cancellationToken)
    {
        var error = await _content.SetDeletedAsync(type, id, true, cancellationToken);
        TempData[error == null ? "Success" : "Error"] = error ?? "Content archived. It can be restored by an admin.";
        return RedirectToAction(nameof(Content), new { type });
    }

    [HttpPost("content/restore"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreContent(string? type, int id, CancellationToken cancellationToken)
    {
        var error = await _content.SetDeletedAsync(type, id, false, cancellationToken);
        TempData[error == null ? "Success" : "Error"] = error ?? "Content restored.";
        return RedirectToAction(nameof(Content), new { type, includeDeleted = true });
    }

    [HttpGet("artists")]
    public async Task<IActionResult> Artists()
    {
        var artists = await _db.ArtistProfiles.AsNoTracking().IgnoreQueryFilters()
            .Where(profile => profile.Status == ArtistStatus.Pending
                && profile.User.AdminSuspendedAt == null
                && profile.User.AdminArchivedAt == null)
            .OrderBy(profile => profile.CreatedAt)
            .Select(profile => new PendingArtistViewModel
            {
                ProfileId = profile.Id,
                UserId = profile.UserId,
                StageName = profile.StageName,
                Email = profile.User.Email,
                College = profile.User.College,
                CreatedAt = profile.CreatedAt
            })
            .ToListAsync();

        return View(new AdminArtistsViewModel { Artists = artists });
    }

    [HttpPost("approve"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var updated = await ReviewArtistAsync(id, ArtistStatus.Approved, null);

        TempData[updated == 1 ? "Success" : "Error"] = updated == 1
            ? "Artist approved. They can now publish tracks."
            : "That pending artist could not be found or has already been reviewed.";
        return RedirectToAction(nameof(Artists));
    }

    [HttpPost("reject"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? reason)
    {
        var note = reason?.Trim();
        if (string.IsNullOrWhiteSpace(note) || note.Length > 300)
        {
            TempData["Error"] = "Enter a rejection reason up to 300 characters.";
            return RedirectToAction(nameof(Artists));
        }

        var updated = await ReviewArtistAsync(id, ArtistStatus.Rejected, note);

        TempData[updated == 1 ? "Success" : "Error"] = updated == 1
            ? "Artist application rejected."
            : "That pending artist could not be found or has already been reviewed.";
        return RedirectToAction(nameof(Artists));
    }

    private async Task<int> ReviewArtistAsync(int id, ArtistStatus status, string? note)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();
        var updated = await _db.ArtistProfiles
            .Where(profile => profile.Id == id && profile.Status == ArtistStatus.Pending)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(profile => profile.Status, status)
                .SetProperty(profile => profile.ReviewNote, note));
        if (updated == 1)
        {
            var artistId = await _db.ArtistProfiles.Where(profile => profile.Id == id)
                .Select(profile => profile.UserId).SingleAsync();
            await _notifications.AddArtistReviewAsync(artistId, status == ArtistStatus.Approved);
            await _db.SaveChangesAsync();
        }
        await transaction.CommitAsync();
        return updated;
    }

    [HttpGet("reports")]
    public async Task<IActionResult> Reports()
    {
        var takedownReports = await _db.TakedownReports.AsNoTracking().IgnoreQueryFilters()
            .Include(report => report.Track)
                .ThenInclude(track => track!.Uploader)
                    .ThenInclude(user => user!.ArtistProfile)
            .Include(report => report.Reporter)
            .OrderByDescending(report => report.CreatedAt)
            .Take(200)
            .ToListAsync();

        var dedicationReports = await _db.DedicationReports.AsNoTracking().IgnoreQueryFilters()
            .Include(report => report.Dedication)
                .ThenInclude(dedication => dedication!.Track)
            .Include(report => report.Reporter)
            .OrderByDescending(report => report.CreatedAt)
            .Take(200)
            .ToListAsync();

        return View(new AdminReportsViewModel
        {
            TakedownReports = takedownReports,
            DedicationReports = dedicationReports
        });
    }

    [HttpPost("resolvereport"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveReport(string? reportType, int id, string? resolution)
    {
        if (resolution is not ("take-down" or "dismiss"))
        {
            TempData["Error"] = "Choose a valid report action.";
            return RedirectToAction(nameof(Reports));
        }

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
                return RedirectToAction(nameof(Reports));
            }
            if (takeDown && report.Track == null)
            {
                TempData["Error"] = "The reported track no longer exists; dismiss this report instead.";
                return RedirectToAction(nameof(Reports));
            }

            if (takeDown) report.Track!.Visibility = TrackVisibility.Draft;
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
                return RedirectToAction(nameof(Reports));
            }
            if (takeDown && report.Dedication == null)
            {
                TempData["Error"] = "The dedication no longer exists; dismiss this report instead.";
                return RedirectToAction(nameof(Reports));
            }
            if (takeDown) report.Dedication!.IsHidden = true;
            report.Status = status;
        }
        else
        {
            TempData["Error"] = "Choose a valid report type.";
            return RedirectToAction(nameof(Reports));
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = !takeDown
            ? "The report was dismissed."
            : reportType == "dedication"
                ? "The dedication was hidden and the report marked as actioned."
                : "The track was taken down and the report marked as actioned.";
        return RedirectToAction(nameof(Reports));
    }
}

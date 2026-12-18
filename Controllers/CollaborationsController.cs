using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[MusicNavigation]
[Authorize]
[Route("collaborations")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CollaborationsController(ApplicationDbContext db) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private IQueryable<CollaborationRequest> ActiveRequests() => db.CollaborationRequests
        .Where(r => r.Owner.AdminArchivedAt == null && r.Owner.AdminSuspendedAt == null && r.Owner.ArtistProfile != null && r.Owner.ArtistProfile.Status == ArtistStatus.Approved);
    private IQueryable<CollaborationApplication> ActiveApplications() => db.CollaborationApplications
        .Where(a => a.Applicant.AdminArchivedAt == null && a.Applicant.AdminSuspendedAt == null && a.Applicant.ArtistProfile != null && a.Applicant.ArtistProfile.Status == ArtistStatus.Approved);
    private async Task<bool> Approved() => User.IsInRole(RoleNames.Artist) && await db.ArtistProfiles.AnyAsync(p => p.UserId == UserId && p.Status == ArtistStatus.Approved);
    private IActionResult Notice(string message) { TempData["CollaborationNotice"] = message; return RedirectToAction(nameof(Index)); }
    private async Task<IActionResult> Save(string message)
    {
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Notice("This project changed. Refresh and try again."); }
        return Notice(message);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? role, string? genre)
    {
        if (role != null && !CollaborationRules.Roles.Contains(role)) role = null;
        if (genre != null && !CollaborationRules.Genres.Contains(genre)) genre = null;
        var approved = await Approved();
        var admin = User.IsInRole(RoleNames.Admin);
        var board = ActiveRequests().AsNoTracking().Include(r => r.Owner).ThenInclude(u => u.ArtistProfile)
            .Where(r => r.Status == CollaborationStatus.Open);
        if (role != null) board = board.Where(r => r.Role == role);
        if (genre != null) board = board.Where(r => r.Genre == genre);
        var mine = await db.CollaborationRequests.AsNoTracking().Where(r => r.OwnerId == UserId)
            .OrderByDescending(r => r.CreatedAt).ToListAsync();
        var mineIds = mine.Select(r => r.Id).ToList();
        var incoming = await ActiveApplications().AsNoTracking().Where(a => mineIds.Contains(a.RequestId))
            .Include(a => a.Applicant).ThenInclude(u => u.ArtistProfile).OrderBy(a => a.CreatedAt).ToListAsync();
        foreach (var request in mine) request.Applications = incoming.Where(a => a.RequestId == request.Id).ToList();
        var applications = await db.CollaborationApplications.AsNoTracking().Where(a => a.ApplicantId == UserId)
            .Include(a => a.Request).OrderByDescending(a => a.CreatedAt).ToListAsync();
        var review = admin ? await ActiveRequests().AsNoTracking().Include(r => r.Owner).ThenInclude(u => u.ArtistProfile)
            .Where(r => r.Status == CollaborationStatus.Pending || r.Status == CollaborationStatus.Open)
            .OrderBy(r => r.Status).ThenByDescending(r => r.CreatedAt).ToListAsync() : new List<CollaborationRequest>();
        return View(new CollaborationViewModel { IsApprovedArtist = approved, IsAdmin = admin, Role = role, Genre = genre,
            Board = await board.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(100).ToListAsync(),
            Mine = mine, Applications = applications, Review = review, AppliedIds = applications.Select(a => a.RequestId).ToHashSet() });
    }

    [Authorize(Policy = "ApprovedArtist"), HttpPost("create")]
    public async Task<IActionResult> Create(string? role, string? genre, string? projectType)
    {
        if (!ModelState.IsValid || !CollaborationRules.IsValid(role, genre, projectType)) return BadRequest();
        if (await db.CollaborationRequests.CountAsync(r => r.OwnerId == UserId && (r.Status == CollaborationStatus.Open || r.Status == CollaborationStatus.Pending)) >= 10)
            return Notice("Close an existing request before creating another (limit: 10 open or pending requests).");
        db.CollaborationRequests.Add(new CollaborationRequest { OwnerId = UserId, Role = role!, Genre = genre!, ProjectType = projectType!, Status = CollaborationStatus.Pending });
        return await Save("Request submitted for administrator review.");
    }

    [Authorize(Policy = "ApprovedArtist"), HttpPost("apply")]
    public async Task<IActionResult> Apply(int id)
    {
        if (!ModelState.IsValid) return BadRequest();
        var request = await ActiveRequests().SingleOrDefaultAsync(r => r.Id == id);
        if (request == null) return NotFound();
        if (!CollaborationRules.CanApply(request, UserId)) return BadRequest();
        if (await db.CollaborationApplications.AnyAsync(a => a.RequestId == id && a.ApplicantId == UserId)) return Notice("You already responded to this project.");
        db.CollaborationApplications.Add(new CollaborationApplication { RequestId = id, ApplicantId = UserId, Status = CollaborationApplicationStatus.Pending });
        // A write to the request's rowversion protects against concurrent closing/review.
        db.Entry(request).Property(r => r.Status).IsModified = true;
        try { return await Save("Application submitted."); }
        catch (DbUpdateException) { return Notice("Could not submit. The project or your application may have changed; refresh and retry."); }
    }

    [Authorize(Policy = "ApprovedArtist"), HttpPost("decide")]
    public async Task<IActionResult> Decide(int id, string applicantId, bool accept)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(applicantId)) return BadRequest();
        var request = await ActiveRequests().SingleOrDefaultAsync(r => r.Id == id && r.OwnerId == UserId);
        if (request == null) return NotFound();
        var application = await ActiveApplications().SingleOrDefaultAsync(a => a.RequestId == id && a.ApplicantId == applicantId);
        if (application == null) return NotFound();
        if (!CollaborationRules.CanDecide(request, application, UserId)) return BadRequest();
        application.Status = accept ? CollaborationApplicationStatus.Accepted : CollaborationApplicationStatus.Declined;
        db.Entry(request).Property(r => r.Status).IsModified = true;
        return await Save(accept ? "Application accepted." : "Application declined.");
    }

    [HttpPost("withdraw")]
    public async Task<IActionResult> Withdraw(int id)
    {
        if (!ModelState.IsValid) return BadRequest();
        var application = await db.CollaborationApplications.SingleOrDefaultAsync(a => a.RequestId == id && a.ApplicantId == UserId);
        if (application == null) return NotFound();
        if (!CollaborationRules.CanWithdraw(application, UserId)) return BadRequest();
        application.Status = CollaborationApplicationStatus.Withdrawn;
        return await Save("Application withdrawn.");
    }

    [HttpPost("close")]
    public async Task<IActionResult> Close(int id)
    {
        if (!ModelState.IsValid) return BadRequest();
        var request = await db.CollaborationRequests.SingleOrDefaultAsync(r => r.Id == id && r.OwnerId == UserId);
        if (request == null) return NotFound();
        if (request.Status is not (CollaborationStatus.Pending or CollaborationStatus.Open)) return BadRequest();
        request.Status = CollaborationStatus.Closed;
        return await Save("Request closed.");
    }

    [Authorize(Roles = RoleNames.Admin), HttpPost("review")]
    public async Task<IActionResult> Review(int id, string decision)
    {
        if (!ModelState.IsValid) return BadRequest();
        var request = await ActiveRequests().SingleOrDefaultAsync(r => r.Id == id);
        if (request == null) return NotFound();
        if (request.Status == CollaborationStatus.Pending && decision == "approve") request.Status = CollaborationStatus.Open;
        else if (request.Status == CollaborationStatus.Pending && decision == "reject") request.Status = CollaborationStatus.Rejected;
        else if (request.Status == CollaborationStatus.Open && decision == "close") request.Status = CollaborationStatus.Closed;
        else return BadRequest();
        db.RecordAdmin(UserId, $"Collaboration set to {request.Status}", "Collaboration", id);
        return await Save("Review saved.");
    }
}

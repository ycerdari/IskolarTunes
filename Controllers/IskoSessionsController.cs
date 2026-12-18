using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[MusicNavigation]
[Authorize, Route("isko-sessions"), AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IskoSessionsController(ApplicationDbContext db) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private static DateOnly Today => IskoSessionRules.Today(DateTime.UtcNow);
    private IQueryable<Track> EligibleTracks() => db.Tracks.PublicTracks().Where(t => !t.IsExplicit);
    private IQueryable<SessionAudition> ActiveAuditions() => db.SessionAuditions.Where(a =>
        a.Artist.AdminArchivedAt == null && a.Artist.AdminSuspendedAt == null &&
        a.Artist.ArtistProfile != null && a.Artist.ArtistProfile.Status == ArtistStatus.Approved);
    private IActionResult Notice(string text) { TempData["SessionNotice"] = text; return RedirectToAction(nameof(Index)); }
    private async Task<IActionResult> Save(string text)
    {
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Notice("This opportunity changed. Refresh and try again."); }
        catch (DbUpdateException) { return Notice("Unable to save the request. It may already exist; refresh and try again."); }
        return Notice(text);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? eventType)
    {
        var today = Today;
        var admin = User.IsInRole(RoleNames.Admin);
        var artist = User.IsInRole(RoleNames.Artist) && await db.ArtistProfiles.AnyAsync(p => p.UserId == UserId && p.Status == ArtistStatus.Approved);
        if (eventType != null && !IskoSessionRules.EventTypes.Contains(eventType)) eventType = null;
        var board = db.IskoSessions.AsNoTracking().Where(s => !s.Closed && s.ApplyUntil >= today && s.EventDay > today);
        if (eventType != null) board = board.Where(s => s.EventType == eventType);
        var mine = await db.SessionAuditions.AsNoTracking().Include(a => a.Session)
            .Where(a => a.ArtistId == UserId).OrderByDescending(a => a.CreatedAt).ToListAsync();
        var review = admin ? await ActiveAuditions().AsNoTracking().Include(a => a.Session)
            .Include(a => a.Artist).ThenInclude(a => a.ArtistProfile)
            .Where(a => !a.Session.Closed && a.Session.EventDay >= today)
            .OrderByDescending(a => a.CreatedAt).ToListAsync() : new List<SessionAudition>();
        var trackIds = mine.Concat(review).Select(a => a.TrackId).Distinct().ToArray();
        var tracks = await EligibleTracks().AsNoTracking().Include(t => t.Uploader).ThenInclude(u => u!.ArtistProfile)
            .Where(t => trackIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        return View(new IskoSessionsViewModel
        {
            Today = today, IsAdmin = admin, IsArtist = artist, EventType = eventType,
            Events = await board.OrderBy(s => s.ApplyUntil).ThenBy(s => s.Id).Take(100).ToListAsync(),
            ManagedEvents = admin ? await db.IskoSessions.AsNoTracking().OrderByDescending(s => s.EventDay).Take(100).ToListAsync() : [],
            Mine = mine, Review = review, AuditionTracks = tracks,
            MyTracks = artist ? await EligibleTracks().AsNoTracking().Where(t => t.UploaderId == UserId)
                .OrderBy(t => t.Title).ThenBy(t => t.Id).Take(200).ToListAsync() : []
        });
    }

    [Authorize(Roles = RoleNames.Admin), HttpPost("create")]
    public async Task<IActionResult> Create(string? title, string? eventType, DateOnly applyUntil, DateOnly eventDay)
    {
        title = title?.Trim();
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(title) || title.Length > 100 ||
            eventType == null || !IskoSessionRules.EventTypes.Contains(eventType) ||
            !IskoSessionRules.ValidDates(Today, applyUntil, eventDay))
            return Notice("Enter a valid event title, category and future event date. Applications must close before the event.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var session = new IskoSession { Title = title, EventType = eventType, ApplyUntil = applyUntil, EventDay = eventDay };
        db.IskoSessions.Add(session);
        try
        {
            await db.SaveChangesAsync();
            db.RecordAdmin(UserId, "Session created", "Session", session.Id);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Notice("Campus opportunity published.");
        }
        catch (DbUpdateException) { return Notice("Unable to publish the opportunity. Please try again."); }
    }

    [Authorize(Policy = "ApprovedArtist"), HttpPost("apply")]
    public async Task<IActionResult> Apply(int id, int trackId)
    {
        if (!ModelState.IsValid) return BadRequest();
        var session = await db.IskoSessions.SingleOrDefaultAsync(s => s.Id == id);
        if (session == null) return NotFound();
        if (!IskoSessionRules.CanApply(session, Today)) return Notice("Applications are closed.");
        if (!await EligibleTracks().AnyAsync(t => t.Id == trackId && t.UploaderId == UserId)) return BadRequest();
        if (await db.SessionAuditions.AnyAsync(a => a.SessionId == id && a.ArtistId == UserId)) return Notice("You have already responded to this opportunity.");
        db.SessionAuditions.Add(new SessionAudition { SessionId = id, ArtistId = UserId, TrackId = trackId });
        db.Entry(session).Property(s => s.Closed).IsModified = true;
        return await Save("Your audition was submitted for review.");
    }

    [Authorize(Roles = RoleNames.Admin), HttpPost("decide")]
    public async Task<IActionResult> Decide(int id, string artistId, bool? accept)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(artistId) || accept == null) return BadRequest();
        var session = await db.IskoSessions.SingleOrDefaultAsync(s => s.Id == id);
        var audition = await ActiveAuditions().SingleOrDefaultAsync(a => a.SessionId == id && a.ArtistId == artistId);
        if (session == null || audition == null) return NotFound();
        if (!IskoSessionRules.CanReview(session, audition, Today)) return BadRequest();
        if (accept.Value && !await EligibleTracks().AnyAsync(t => t.Id == audition.TrackId && t.UploaderId == audition.ArtistId))
            return Notice("This audition track is no longer available. It cannot be accepted.");
        db.RecordAdmin(UserId, accept.Value ? "Audition accepted" : "Audition declined", "Session", id, relatedId: artistId);
        audition.Status = accept.Value ? SessionAuditionStatus.Accepted : SessionAuditionStatus.Declined;
        db.Entry(session).Property(s => s.Closed).IsModified = true;
        return await Save(accept.Value ? "Audition accepted." : "Audition declined.");
    }

    [HttpPost("withdraw")]
    public async Task<IActionResult> Withdraw(int id)
    {
        if (!ModelState.IsValid) return BadRequest();
        var audition = await db.SessionAuditions.Include(a => a.Session).SingleOrDefaultAsync(a => a.SessionId == id && a.ArtistId == UserId);
        if (audition == null) return NotFound();
        if (!IskoSessionRules.CanWithdraw(audition) || Today > audition.Session.EventDay) return BadRequest();
        audition.Status = SessionAuditionStatus.Withdrawn;
        return await Save("Audition withdrawn.");
    }

    [Authorize(Roles = RoleNames.Admin), HttpPost("close")]
    public async Task<IActionResult> Close(int id)
    {
        if (!ModelState.IsValid) return BadRequest();
        var session = await db.IskoSessions.SingleOrDefaultAsync(s => s.Id == id);
        if (session == null) return NotFound();
        if (session.Closed) return Notice("This opportunity is already closed.");
        db.RecordAdmin(UserId, "Session closed", "Session", id);
        session.Closed = true;
        return await Save("Opportunity closed. Existing decisions remain visible to applicants.");
    }
}

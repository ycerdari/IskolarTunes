using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IskolarTunes.Controllers;

[Authorize]
public class TracksController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly UserSettingsService _settings;

    public TracksController(ApplicationDbContext context, UserManager<ApplicationUser> userManager,
        UserSettingsService settings)
    {
        _context = context;
        _userManager = userManager;
        _settings = settings;
    }

    [HttpGet]
    public async Task<IActionResult> Trending()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var since = DateTime.UtcNow.AddDays(-7);
        if (userId == null) return Challenge();
        var prefs = await _settings.GetAllAsync(userId);
        var all = _context.Tracks.AsNoTracking().PublicTracks(prefs["expl"] != "0");
        var fair = prefs["fair"] == "1";
        ViewData["FairRotation"] = fair;
        var query = all.Select(t => new TrendingTrackViewModel
        {
            Id = t.Id,
            Title = t.Title,
            ArtistName = t.Uploader!.ArtistProfile!.StageName,
            ArtistId = t.UploaderId,
            HasCover = t.CoverImagePath != null && t.CoverImagePath != "",
            WeeklyPlays = t.Plays.Count(p => p.PlayedAt >= since),
            LikeCount = t.Likes.Count(),
            LikedByMe = t.Likes.Any(l => l.UserId == userId)
        });
        List<TrendingTrackViewModel> items;
        if (fair)
        {
            var ids = (await FairRotation.PickAsync(all, DateTime.UtcNow)).ToArray();
            var selected = await query.Where(t => ids.Contains(t.Id)).ToListAsync();
            var byId = selected.ToDictionary(t => t.Id);
            items = ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        }
        else
        {
            items = await query.Where(x => x.WeeklyPlays > 0)
                .OrderByDescending(x => x.WeeklyPlays).ThenByDescending(x => x.LikeCount)
                .ThenBy(x => x.Id).Take(20).ToListAsync();
        }
        return View(items);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLike(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        if (!await _context.Tracks.ViewableTracks().AnyAsync(t => t.Id == id)) return NotFound();

        var like = await _context.TrackLikes
            .FirstOrDefaultAsync(l => l.TrackId == id && l.UserId == userId);

        TrackLike? likeToAdd = null;
        if (like == null)
        {
            likeToAdd = new TrackLike { TrackId = id, UserId = userId };
            _context.TrackLikes.Add(likeToAdd);
        }
        else
        {
            _context.TrackLikes.Remove(like);
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (likeToAdd != null && IsUniqueConstraintViolation(ex))
        {
            _context.Entry(likeToAdd).State = EntityState.Detached;
        }

        var allowExplicit = await _settings.AllowsExplicitAsync(userId);
        var summary = await _context.Tracks.ViewableTracks().Where(t => t.Id == id)
            .Select(t => new
            {
                Liked = t.Likes.Any(l => l.UserId == userId),
                Count = t.Likes.Count(),
                Favorites = _context.Tracks.PublicTracks(allowExplicit).Count(song => song.Likes.Any(l => l.UserId == userId))
            }).SingleOrDefaultAsync();
        if (summary == null) return NotFound();
        var (liked, count, favoriteCount) = (summary.Liked, summary.Count, summary.Favorites);
        return Json(new
        {
            ok = true,
            message = "",
            data = new { liked, count, favoriteCount },
            liked,
            count,
            favoriteCount
        });
    }

    [HttpGet]
    public async Task<IActionResult> FavoriteCount()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();

        var allowExplicit = await _settings.AllowsExplicitAsync(userId);
        var count = await _context.Tracks.PublicTracks(allowExplicit)
            .CountAsync(t => t.Likes.Any(l => l.UserId == userId));
        return Json(new { ok = true, message = "", data = new { count }, count });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPlay(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();

        var prefs = await _settings.GetAllAsync(userId);
        if (prefs["priv"] == "1") return NoContent();
        var allowExplicit = prefs["expl"] != "0";

        var info = await _context.Tracks.AsNoTracking().ViewableTracks(allowExplicit, userId)
            .Where(t => t.Id == id)
            .Select(t => new { t.UploaderId, t.DurationSeconds })
            .FirstOrDefaultAsync();
        if (info == null) return NotFound();
        if (info.UploaderId == userId) return NoContent();

        var windowSeconds = Math.Clamp(info.DurationSeconds, 30, 180);
        await using var transaction = await _context.Database.BeginTransactionAsync();

        // Serialize the hourly check across tracks and app instances for this listener.
        // A transaction-owned lock is released on commit or rollback.
        var resource = "IskolarTunes:RecordPlay:" + userId;
        try
        {
            await _context.Database.ExecuteSqlAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {resource},
                    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
                IF @result < 0 THROW 51001, 'Could not acquire listener play lock.', 1;
                """);
        }
        catch (SqlException ex) when (ex.Number == 51001)
        {
            Response.Headers["Retry-After"] = "5";
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var hourAgo = DateTime.UtcNow.AddHours(-1);
        if (await _context.TrackPlays.CountAsync(p => p.UserId == userId && p.PlayedAt > hourAgo) >= 120)
            return NoContent();

        // Lock this track row so simultaneous play requests for it run one at a time.
        var trackFound = await _context.Tracks
            .ViewableTracks(allowExplicit, userId)
            .Where(t => t.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.PlayCount, t => t.PlayCount));
        if (trackFound == 0) return NotFound();

        var recent = DateTime.UtcNow.AddSeconds(-windowSeconds);
        var alreadyRecorded = await _context.TrackPlays.AnyAsync(
            p => p.TrackId == id && p.UserId == userId && p.PlayedAt > recent);
        if (alreadyRecorded)
        {
            await transaction.CommitAsync();
            return NoContent();
        }

        _context.TrackPlays.Add(new TrackPlay { TrackId = id, UserId = userId });
        await _context.SaveChangesAsync();

        await _context.Tracks
            .Where(t => t.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.PlayCount, t => t.PlayCount + 1));

        await transaction.CommitAsync();
        return NoContent();
    }

    // READ (list + legacy search redirect)
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Index(string? search, int page = 1, bool queue = false)
    {
        if (page is < 1 or > 1000000) return BadRequest();
        if (!string.IsNullOrWhiteSpace(search))
            return RedirectToAction("Index", "Search", new { q = search.Trim() });

        if (User.Identity?.IsAuthenticated != true)
        {
            if (queue) return Challenge();
            return await GuestDiscovery.Show(this, _context, "Tracks", page);
        }

        var viewerId = _userManager.GetUserId(User);
        var allowExplicit = await _settings.AllowsExplicitAsync(viewerId);

        var query = _context.Tracks.PublicTracks(allowExplicit);

        ViewData["Search"] = search;
        ViewData["UserId"] = viewerId;
        var tracks = await query.OrderByDescending(t => t.UploadedAt).ThenBy(t => t.Id)
            .Skip((page - 1) * 60).Take(61).ForDisplay(viewerId).ToListAsync();
        ViewData["Page"] = page;
        ViewData["HasMore"] = tracks.Count > 60;
        if (tracks.Count > 60) tracks.RemoveAt(60);
        if (tracks.Count > 0)
        {
            // Aggregate only the visible page, without loading individual likes.
            var ids = tracks.Select(t => t.Id).ToArray();
            var totals = await _context.TrackLikes.Where(l => ids.Contains(l.TrackId))
                .GroupBy(l => l.TrackId)
                .Select(g => new { Id = g.Key, Count = g.Count(), Mine = g.Max(l => l.UserId == viewerId ? 1 : 0) })
                .ToDictionaryAsync(g => g.Id);
            foreach (var track in tracks)
            {
                if (!totals.TryGetValue(track.Id, out var total)) continue;
                track.LikeCount = total.Count;
                track.LikedByMe = total.Mine == 1;
            }
        }
        if (queue) return Json(new { ok = true, message = "", data = new
        {
            hasMore = ViewData["HasMore"],
            tracks = tracks.Select(t => new { t.Id, t.Title, artist = t.ArtistName,
                t.Genre, t.College, duration = t.DurationSeconds, liked = t.LikedByMe,
                hasCover = t.HasCover })
        } });
        return View(tracks);
    }

    // READ (one)
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null) return NotFound();
        if (User.Identity?.IsAuthenticated != true)
            return await GuestDiscovery.Show(this, _context, "Track", track: id);

        var viewerId = _userManager.GetUserId(User);
        var allowExplicit = await _settings.AllowsExplicitAsync(viewerId);

        var track = await _context.Tracks
            .ViewableTracks(allowExplicit, viewerId)
            .Where(t => t.Id == id).ForDisplay(viewerId, details: true).SingleOrDefaultAsync();

        if (track == null) return NotFound();
        var ct = HttpContext.RequestAborted;
        var extras = await _context.Tracks.AsNoTracking().ViewableTracks(allowExplicit, viewerId)
            .Where(t => t.Id == track.Id)
            .Select(t => new
            {
                Plays = t.UploaderId == viewerId || !_context.UserSettings.Any(s =>
                    s.UserId == t.UploaderId && s.Key == "pubplays" && s.Value == "0") ? (int?)t.PlayCount : null,
                Text = _context.Lyrics.Where(l => l.TrackId == t.Id && l.AudioVersion == t.AudioFilePath)
                    .Select(l => l.Text).FirstOrDefault()
            }).SingleOrDefaultAsync(ct);
        if (extras == null) return NotFound();
        track.Plays = extras.Plays;
        if (extras.Text != null)
        {
            try { track.Lyrics = LyricSheet.Parse(extras.Text, track.DurationSeconds); }
            catch (FormatException) { /* Ignore malformed legacy sheets. */ }
        }
        track.Related = await _context.Tracks.PublicTracks(allowExplicit)
            .Where(t => t.Id != track.Id && (t.UploaderId == track.UploaderId ||
                (track.Genre != null && track.Genre != "" && t.Genre == track.Genre)))
            .OrderByDescending(t => t.UploaderId == track.UploaderId).ThenByDescending(t => t.PlayCount)
            .ThenBy(t => t.Id).Take(4).ForDisplay(viewerId).ToListAsync(ct);
        ViewData["UserId"] = viewerId;
        return View(track);
    }

    // Artist uploads and edits are managed in Studio; keep these URLs as redirects for existing links.
    [HttpGet]
    public IActionResult Create() => RedirectToAction(nameof(StudioController.Create), "Studio");

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Create(TrackFormViewModel model) => RedirectToAction(nameof(StudioController.Create), "Studio");

    [HttpGet]
    public IActionResult Edit(int? id) => id == null
        ? NotFound()
        : RedirectToAction(nameof(StudioController.Edit), "Studio", new { id });

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Edit(int id, TrackFormViewModel model) =>
        RedirectToAction(nameof(StudioController.Edit), "Studio", new { id });

    // Legacy delete links now lead artists to the Studio track manager.
    [HttpGet]
    public IActionResult Delete(int? id) => RedirectToAction(nameof(StudioController.Tracks), "Studio");

    [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
    public IActionResult DeleteConfirmed(int id) => RedirectToAction(nameof(StudioController.Tracks), "Studio");

    // Helpers
    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        for (Exception? cause = exception; cause != null; cause = cause.InnerException)
        {
            if (cause is SqlException sqlException && sqlException.Number is 2601 or 2627)
                return true;
        }

        return false;
    }

    }

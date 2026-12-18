using System.Security.Claims;
using System.Text.Json;
using IskolarTunes.Models;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("settings")]
public class SettingsController : Controller
{
    private static readonly string[] ClientKeys =
    {
        "theme", "txt", "dens", "rmot", "hic", "focus", "spin", "lang",
                "autoplay", "rep", "xfade", "gapless", "norm", "eq", "eqLow", "eqMid", "eqHigh", "saver", "mono", "showpnl", "keyson", "announce", "priv"
    };

    private readonly UserSettingsService _settings;
    private readonly ProfileService _profile;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ApplicationDbContext _db;
    private readonly DedicationService _dedications;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<SettingsController> _logger;

    public SettingsController(
    UserSettingsService settings,
    ProfileService profile,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ApplicationDbContext db,
    DedicationService dedications,
    IWebHostEnvironment environment,
    ILogger<SettingsController> logger)
    {
        _settings = settings;
        _profile = profile;
        _userManager = userManager;
        _signInManager = signInManager;
        _db = db;
        _dedications = dedications;
        _environment = environment;
        _logger = logger;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private IActionResult Fail(params FieldError[] errors) =>
        BadRequest(new
        {
            ok = false,
            message = errors.FirstOrDefault()?.Message ?? "Invalid request.",
            data = (object?)null,
            errors = errors.Select(e => new { field = e.Field, message = e.Message })
        });

    // ---- Page ----
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();

        var logins = await _userManager.GetLoginsAsync(user);
        var vm = new SettingsViewModel
        {
            Values = await _settings.GetAllAsync(UserId),
            Profile = await _profile.LoadAsync(UserId),
            Security = new SecurityInfo
            {
                Email = user.Email ?? string.Empty,
                HasPassword = await _userManager.HasPasswordAsync(user),
                TwoFactorEnabled = await _userManager.GetTwoFactorEnabledAsync(user),
                RecoveryCodesLeft = await _userManager.CountRecoveryCodesAsync(user),
                Providers = logins.Select(l => l.ProviderDisplayName ?? l.LoginProvider).ToList()
            },
            ReportableTracks = await _db.Tracks.AsNoTracking().PublicTracks(await _settings.AllowsExplicitAsync(UserId))
                .OrderBy(track => track.Title)
                .Select(track => new TrackReportOptionViewModel
                {
                    Id = track.Id,
                    Title = track.Title,
                    ArtistName = track.Uploader!.ArtistProfile!.StageName
                })
                .Take(200)
                .ToListAsync()
        };
        return View(vm);
    }

    [HttpGet("report")]
    public async Task<IActionResult> Report(int trackId)
    {
        var allowed = await _settings.AllowsExplicitAsync(UserId);
        var track = await _db.Tracks.AsNoTracking().PublicTracks(allowed)
            .Where(t => t.Id == trackId)
            .Select(t => new TrackReportOptionViewModel
            {
                Id = t.Id, Title = t.Title, ArtistName = t.Uploader!.ArtistProfile!.StageName
            }).SingleOrDefaultAsync();
        return track == null ? NotFound() : View(track);
    }

    [HttpPost("report-content"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ReportContent(int trackId, string? reason, string category = "Other", bool direct = false)
    {
        if (string.IsNullOrWhiteSpace(UserId)) return Challenge();
        if (category is not ("Copyright" or "Harassment" or "Misleading credits" or "Explicit labeling" or "Other"))
            return BadRequest();
        IActionResult Finish() => direct ? RedirectToAction(nameof(Report), new { trackId })
            : Redirect($"{Url.Action(nameof(Index)) ?? "/settings"}#about");
        var normalizedReason = reason?.Trim();
        if (!string.IsNullOrEmpty(normalizedReason) && category != "Other")
            normalizedReason = $"[{category}] {normalizedReason}";
        if (string.IsNullOrWhiteSpace(normalizedReason) || normalizedReason.Length > 300 || reason!.Trim().Length > 275)
        {
            TempData["Error"] = "Enter a reason up to 275 characters.";
            return Finish();
        }

        var allowed = await _settings.AllowsExplicitAsync(UserId);
        await using var transaction = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (!await _db.Tracks.PublicTracks(allowed).AnyAsync(track => track.Id == trackId))
            return NotFound();
        
        if (await _db.TakedownReports.AnyAsync(r => r.TrackId == trackId
        && r.ReporterUserId == UserId
        && r.Status == ModerationReportStatus.Open))
        {
            TempData["Error"] = "You already reported this track. We are reviewing it.";
            return Finish();
        }

        _db.TakedownReports.Add(new TakedownReport
        {
            TrackId = trackId,
            ReporterUserId = UserId,
            Reason = normalizedReason,
            Status = ModerationReportStatus.Open,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = "Thanks, your report was submitted for review.";
        return Finish();
    }

    // ---- Preferences ----
    [HttpGet("prefs")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Prefs()
    {
        var all = await _settings.GetAllAsync(UserId);
        return Json(ClientKeys.ToDictionary(k => k, k => all[k]));
    }

    [HttpPost("save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string? key, string? value)
    {
        if (string.IsNullOrEmpty(key) || value == null) return BadRequest();
        var ok = await _settings.SetAsync(UserId, key, value);
        return ok ? Ok() : BadRequest();
    }

    [HttpPost("reset")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset()
    {
        await _settings.ResetAsync(UserId);
        return RedirectToAction("Index", "Settings", new { }, "advanced");
    }

    // ---- Profile ----
    [HttpPost("profile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveProfile([FromBody] ProfileInput? input)
    {
        if (input == null) return Fail(new FieldError("", "Invalid request."));

        var errors = new List<FieldError>();
        foreach (var entry in ModelState.Where(e => e.Value != null && e.Value.Errors.Count > 0))
            errors.Add(new FieldError(entry.Key, entry.Value!.Errors[0].ErrorMessage));

        if (errors.Count == 0)
            errors = await _profile.SaveAsync(UserId, input);

        if (errors.Count > 0) return Fail(errors.ToArray());

        var user = await _userManager.GetUserAsync(User);
        if (user != null) await _signInManager.RefreshSignInAsync(user);

        return Ok(new { ok = true });
    }

    // ---- Security ----
    [HttpPost("password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword([FromBody] PasswordInput? input)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null || input == null) return Fail(new FieldError("Password", "Invalid request."));

        var hasPassword = await _userManager.HasPasswordAsync(user);
        var errors = new List<FieldError>();

        if (hasPassword && string.IsNullOrEmpty(input.CurrentPassword))
            errors.Add(new FieldError("CurrentPassword", "Enter your current password."));
        if (string.IsNullOrEmpty(input.NewPassword))
            errors.Add(new FieldError("NewPassword", "Enter a new password."));
        else if (input.NewPassword != input.ConfirmPassword)
            errors.Add(new FieldError("ConfirmPassword", "The passwords do not match."));

        if (errors.Count > 0) return Fail(errors.ToArray());

        var result = hasPassword
            ? await _userManager.ChangePasswordAsync(user, input.CurrentPassword!, input.NewPassword!)
            : await _userManager.AddPasswordAsync(user, input.NewPassword!);

        if (!result.Succeeded)
        {
            return Fail(result.Errors
                .Select(e => new FieldError(
                    e.Code == nameof(IdentityErrorDescriber.PasswordMismatch) ? "CurrentPassword" : "NewPassword",
                    e.Description))
                .ToArray());
        }

        await _signInManager.RefreshSignInAsync(user);
        return Ok(new { ok = true });
    }

    [HttpPost("signout-everywhere")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SignOutEverywhere()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user != null) await _userManager.UpdateSecurityStampAsync(user);
        await _signInManager.SignOutAsync();
        return RedirectToPage("/Account/Login", new { area = "Identity" });
    }

    // ---- Data ----
    [HttpGet("export")]
    public async Task<IActionResult> Export()
    {
        var data = await _profile.ExportAsync(UserId);
        if (data == null) return NotFound();

        var json = JsonSerializer.SerializeToUtf8Bytes(data, new JsonSerializerOptions { WriteIndented = true });
        return File(json, "application/json", "iskolartunes-data.json");
    }

    [HttpPost("delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAccount([FromBody] DeleteInput? input)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null || input == null) return Fail(new FieldError("Delete", "Invalid request."));

        var typed = input.Confirm ?? string.Empty;
        var hasPassword = await _userManager.HasPasswordAsync(user);
        var confirmed = hasPassword
            ? await _userManager.CheckPasswordAsync(user, typed)
            : string.Equals(typed.Trim(), user.Email, StringComparison.OrdinalIgnoreCase);

        if (!confirmed)
        {
            return Fail(new FieldError("Delete",
                hasPassword ? "That password is not correct." : "Type your email address exactly."));
        }

        var ownedTrackMedia = await _db.Tracks
            .AsNoTracking()
            .Where(track => track.UploaderId == user.Id)
            .Select(track => new { track.AudioFilePath, track.CoverImagePath })
            .ToListAsync();
        var artistPhotoPath = await _db.ArtistProfiles.AsNoTracking()
            .Where(profile => profile.UserId == user.Id)
            .Select(profile => profile.ProfilePhotoPath)
            .SingleOrDefaultAsync();

        await using (var transaction = await _db.Database.BeginTransactionAsync())
        {
            try
            {
                var ownedTrackIds = _db.Tracks.Where(t => t.UploaderId == user.Id).Select(t => t.Id);
                var ownedReleaseIds = _db.Releases.Where(r => r.OwnerId == user.Id).Select(r => r.Id);

                await _db.FolderItems.Where(i =>
                        (i.TrackId != null && ownedTrackIds.Contains(i.TrackId.Value))
                     || (i.ReleaseId != null && ownedReleaseIds.Contains(i.ReleaseId.Value))
                     || _db.Folders.Any(f => f.Id == i.FolderId && f.OwnerId == user.Id)
                     || (i.PlaylistId != null && _db.Playlists.Any(p => p.Id == i.PlaylistId && p.OwnerId == user.Id)))
                    .ExecuteDeleteAsync();
                await _db.LibrarySavedReleases.Where(s => ownedReleaseIds.Contains(s.ReleaseId)).ExecuteDeleteAsync();
                var ownedProfiles = _db.ArtistProfiles.IgnoreQueryFilters().Where(profile => profile.UserId == user.Id).Select(profile => profile.Id);
                await _db.Follows.IgnoreQueryFilters().Where(follow => ownedProfiles.Contains(follow.ArtistProfileId)).ExecuteDeleteAsync();
                await _db.LibrarySavedArtists.Where(s => _db.ArtistProfiles
                    .Any(p => p.Id == s.ArtistProfileId && p.UserId == user.Id)).ExecuteDeleteAsync();
                await _db.TrackLikes
                    .Where(like => like.UserId == user.Id)
                    .ExecuteDeleteAsync();

                await _db.TrackPlays
                    .Where(play => play.UserId == user.Id)
                    .ExecuteDeleteAsync();

                await _dedications.HideForUserTracksAsync(user.Id);

                await _db.Tracks
                    .Where(track => track.UploaderId == user.Id)
                    .ExecuteDeleteAsync();

                await _db.Releases
                    .Where(release => release.OwnerId == user.Id)
                    .ExecuteDeleteAsync();

                await _db.PlaylistGuests.Where(g => g.UserId == user.Id).ExecuteDeleteAsync();
                // Applicant FK uses NO ACTION to avoid SQL Server multiple cascade paths.
                await _db.CollaborationApplications.Where(a => a.ApplicantId == user.Id).ExecuteDeleteAsync();
                // Owned requests and their applications are removed by cascade.

                await _db.DedicationPreferences.Where(p => p.SenderId == user.Id || p.ViewerId == user.Id).ExecuteDeleteAsync();
                await _db.Dedications.IgnoreQueryFilters().Where(d => d.RecipientUserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(d => d.RecipientUserId, (string?)null));
                var result = await _userManager.DeleteAsync(user);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    return Fail(new FieldError("Delete", "We could not delete your account. Please try again."));
                }

                await transaction.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                return Fail(new FieldError("Delete", "We could not delete your account because related data could not be removed."));
            }
        }

        foreach (var track in ownedTrackMedia)
        {
            DeletePrivateUpload(track.AudioFilePath, "audio");
            DeletePrivateUpload(track.CoverImagePath, "covers");
        }
        DeletePrivateUpload(artistPhotoPath, "profile-photos");
        DeletePrivateUpload(ListenerPhotoService.FileName(user.Id), ListenerPhotoService.Folder);

        await _signInManager.SignOutAsync();
        return Ok(new { ok = true, redirect = Url.Action("Index", "Home") });
    }

    private void DeletePrivateUpload(string? fileName, string folder)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return;

        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName)) return;

        var fullPath = Path.Combine(
            PrivateMediaStorage.Root(_environment),
            folder,
            safeName);

        try
        {
            System.IO.File.Delete(fullPath);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Could not delete an account's uploaded media file.");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Permission denied while deleting an account's uploaded media file.");
        }
    }
}

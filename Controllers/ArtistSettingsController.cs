using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;

namespace IskolarTunes.Controllers;

[Authorize(Policy = "AnyArtist")]
[Route("studio/settings")]
public class ArtistSettingsController : Controller
{
    private static readonly HashSet<string> PhotoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp"
    };
    private const long MaxPhotoBytes = 2 * 1024 * 1024;
    private readonly ArtistSettingsService _artistSettings;
    private readonly ArtistAccountService _artistAccounts;
    private readonly UserSettingsService _settings;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<ArtistSettingsController> _logger;

    public ArtistSettingsController(
        ArtistSettingsService artistSettings,
        ArtistAccountService artistAccounts,
        UserSettingsService settings,
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext db,
        IWebHostEnvironment environment,
        ILogger<ArtistSettingsController> logger)
    {
        _artistSettings = artistSettings;
        _artistAccounts = artistAccounts;
        _settings = settings;
        _userManager = userManager;
        _db = db;
        _environment = environment;
        _logger = logger;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var profile = await _artistSettings.LoadProfileAsync(user.Id);
        if (profile == null) return Forbid();

        return View("~/Views/Settings/Artist.cshtml", await BuildPageAsync(user, profile));
    }

    [HttpPost("profile"), ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxPhotoBytes + 128 * 1024)]
    public async Task<IActionResult> SaveProfile(ArtistSettingsProfileViewModel profile)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        string? newPhotoPath = null;
        if (profile.ProfilePhoto is { Length: > 0 } photo)
        {
            var validationError = await ValidatePhotoAsync(photo);
            if (validationError != null)
                ModelState.AddModelError("Profile.ProfilePhoto", validationError);
            else
                newPhotoPath = await SavePhotoAsync(photo);
        }

        if (!ModelState.IsValid)
        {
            if (newPhotoPath != null) DeletePrivateUpload(newPhotoPath, "profile-photos");
            profile.ProfilePhotoPath = await GetCurrentPhotoPathAsync(user.Id);
            return View("~/Views/Settings/Artist.cshtml", await BuildPageAsync(user, profile));
        }

        ArtistSettingsSaveResult result;
        try
        {
            result = await _artistSettings.SaveProfileAsync(user.Id, new ArtistSettingsUpdateInput
            {
                StageName = profile.StageName,
                College = profile.College,
                Bio = profile.Bio,
                PickReleaseId = profile.PickReleaseId,
                Links = (profile.Links ?? [])
                    .Where(link => link != null && !string.IsNullOrWhiteSpace(link.Value))
                    .Select(link => new LinkInput
                    {
                        Platform = link.Platform,
                        Label = link.Label,
                        Value = link.Value,
                        IsPublic = link.IsPublic
                    })
                    .ToList()
            }, newPhotoPath, profile.RemoveProfilePhoto);
        }
        catch
        {
            if (newPhotoPath != null) DeletePrivateUpload(newPhotoPath, "profile-photos");
            throw;
        }

        if (!result.Succeeded)
        {
            if (newPhotoPath != null) DeletePrivateUpload(newPhotoPath, "profile-photos");
            foreach (var error in result.Errors)
                ModelState.AddModelError(error.Field, error.Message);
            profile.ProfilePhotoPath = await GetCurrentPhotoPathAsync(user.Id);
            return View("~/Views/Settings/Artist.cshtml", await BuildPageAsync(user, profile));
        }

        if ((newPhotoPath != null || profile.RemoveProfilePhoto) && result.PreviousPhotoPath != null)
            DeletePrivateUpload(result.PreviousPhotoPath, "profile-photos");

        TempData["Success"] = "Artist profile saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("deactivate"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Challenge();

        var status = await _artistAccounts.GetStatusAsync(userId);
        if (status != ArtistStatus.Approved) return Forbid();

        if (!await _artistAccounts.DeactivateAsync(userId)) return Conflict();
        TempData["ArtistDeactivated"] = true;
        return RedirectToPage("/Account/ArtistPending", new { area = "Identity" });
    }

    [HttpPost("reactivate"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reactivate()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Challenge();
        if (await _artistAccounts.GetStatusAsync(userId) != ArtistStatus.Deactivated) return Forbid();
        if (!await _artistAccounts.ReactivateAsync(userId)) return Conflict();
        return LocalRedirect("/studio");
    }

    private async Task<ArtistSettingsPageViewModel> BuildPageAsync(
        ApplicationUser user,
        ArtistSettingsProfileViewModel profile)
    {
        var logins = await _userManager.GetLoginsAsync(user);
        var security = new SecurityInfo
        {
            Email = user.Email ?? string.Empty,
            HasPassword = await _userManager.HasPasswordAsync(user),
            TwoFactorEnabled = await _userManager.GetTwoFactorEnabledAsync(user),
            RecoveryCodesLeft = await _userManager.CountRecoveryCodesAsync(user),
            Providers = logins.Select(login => login.ProviderDisplayName ?? login.LoginProvider).ToList()
        };
        var status = await _artistAccounts.GetStatusAsync(user.Id);
        if (status == null) return new ArtistSettingsPageViewModel { Profile = profile, Security = security };

        ViewData["ArtistStatus"] = status.Value;
        ViewData["IsArtistSettings"] = true;
        ViewData["ArtistBackUrl"] = status == ArtistStatus.Deactivated ? "/Account/ArtistPending" : "/studio";
        return new ArtistSettingsPageViewModel
        {
            Profile = profile,
            Releases = await _db.Releases.AsNoTracking().Where(r => r.OwnerId == user.Id)
                .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                .Select(r => new ArtistPickOption(r.Id, r.Title, r.ReleaseType, r.Year)).ToListAsync(),
            Values = await _settings.GetAllAsync(user.Id),
            Security = security,
            Status = status.Value
        };
    }

    private async Task<string?> ValidatePhotoAsync(IFormFile photo)
    {
        if (photo.Length > MaxPhotoBytes) return "Choose an image no larger than 2 MB.";
        var extension = Path.GetExtension(photo.FileName);
        if (!PhotoExtensions.Contains(extension)) return "Use a PNG, JPG or WebP image.";

        await using var stream = photo.OpenReadStream();
        try
        {
            var format = await Image.DetectFormatAsync(stream, HttpContext.RequestAborted);
            if (format == null || !format.FileExtensions.Any(fileExtension =>
                    string.Equals("." + fileExtension, extension, StringComparison.OrdinalIgnoreCase)))
                return "The file contents do not match a PNG, JPG or WebP image.";

            stream.Position = 0;
            var image = await Image.IdentifyAsync(stream, HttpContext.RequestAborted);
            if (image == null) return "Choose a valid image file.";
            if (image.Width != image.Height) return "Profile photos must be square.";
            if (image.Width < 400) return "Profile photos must be at least 400 by 400 pixels.";
            return null;
        }
        catch (ImageFormatException)
        {
            return "Choose a valid image file.";
        }
    }

    private async Task<string> SavePhotoAsync(IFormFile photo)
    {
        var extension = Path.GetExtension(photo.FileName).ToLowerInvariant();
        if (extension == ".jpeg") extension = ".jpg";
        var fileName = Guid.NewGuid().ToString("N") + extension;
        var folder = Path.Combine(PrivateMediaStorage.Root(_environment), "profile-photos");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        try
        {
            await using var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await photo.CopyToAsync(destination, HttpContext.RequestAborted);
        }
        catch
        {
            DeletePrivateUpload(fileName, "profile-photos");
            throw;
        }
        return fileName;
    }

    private Task<string?> GetCurrentPhotoPathAsync(string userId) => _db.ArtistProfiles.AsNoTracking()
        .Where(profile => profile.UserId == userId)
        .Select(profile => profile.ProfilePhotoPath)
        .SingleOrDefaultAsync();

    private void DeletePrivateUpload(string fileName, string folder)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName)) return;

        var path = Path.Combine(PrivateMediaStorage.Root(_environment), folder, safeName);
        try
        {
            System.IO.File.Delete(path);
        }
        catch (IOException exception)
        {
            _logger.LogWarning(exception, "Could not delete an artist profile photo.");
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogWarning(exception, "Permission denied while deleting an artist profile photo.");
        }
    }
}

using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IskolarTunes.Controllers;

[Authorize]
public class MediaController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IWebHostEnvironment _env;
    private readonly UserSettingsService _settings;

    public MediaController(ApplicationDbContext context, IWebHostEnvironment env, UserSettingsService settings)
    {
        _context = context;
        _env = env;
        _settings = settings;
    }

    [Authorize(Roles = RoleNames.Admin)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [HttpGet("admin/reports/{reportId:int}/preview")]
    public async Task<IActionResult> ReportPreview(int reportId, CancellationToken ct)
    {
        // Review a reported recording even after moderation, never a trashed file.
        var file = await _context.TakedownReports.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.Id == reportId && r.Track != null && r.Track.OwnerDeletedAt == null
                && r.Track.AdminDeletedAt == null)
            .Select(r => r.Track!.AudioFilePath).SingleOrDefaultAsync(ct);
        return ServeFile(file, "audio", noStore: true);
    }

    [HttpGet("media/audio/{id:int}")]
    public async Task<IActionResult> Audio(int id, bool saver = false)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isAdmin = User.IsInRole(RoleNames.Admin);
        var allowExplicit = isAdmin || await _settings.AllowsExplicitAsync(userId);
        var fileName = await _context.Tracks.AsNoTracking()
            .Where(t => t.Id == id && (isAdmin || t.UploaderId == userId
                || (t.Visibility != TrackVisibility.Draft
                    && (allowExplicit || !t.IsExplicit)               // added
                    && t.Uploader!.ArtistProfile != null
                    && t.Uploader.ArtistProfile.Status == ArtistStatus.Approved)))
            .Select(t => t.AudioFilePath).FirstOrDefaultAsync();
        if (saver && fileName != null && AudioVariants.Available(_env, fileName))
            return ServeFile(AudioVariants.Name(fileName), "variants");
        return ServeFile(fileName, "audio");
    }

    [HttpGet("media/info")]
    public async Task<IActionResult> Info(int id, CancellationToken ct)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user == null) return Challenge();
        var eligible = _context.Tracks.AsNoTracking().ViewableTracks(await _settings.AllowsExplicitAsync(user, ct), user);
        var file = await eligible.Where(t => t.Id == id).Select(t => t.AudioFilePath).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(file)) return NotFound();
        var path = Path.Combine(PrivateMediaStorage.Root(_env), "audio", Path.GetFileName(file));
        try
        {
            using var tags = TagLib.File.Create(path);
            return Json(new { ok = true, message = "", data = new
            {
                saver = AudioVariants.Available(_env, file), bitrate = tags.Properties.AudioBitrate, sampleRate = tags.Properties.AudioSampleRate
            } });
        }
        catch (Exception ex) when (ex is IOException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
        {
            return NotFound();
        }
    }

    // Blind listening serves only eligible public tracks and honors the listener preference.
    [HttpGet("media/unheard/{id:int}")]
    public async Task<IActionResult> UnheardAudio(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var allowExplicit = await _settings.AllowsExplicitAsync(userId);
        var fileName = await _context.Tracks.AsNoTracking().PublicTracks(allowExplicit)
            .Where(t => t.Id == id && t.UploaderId != userId)
            .Select(t => t.AudioFilePath).FirstOrDefaultAsync();
        var result = ServeFile(fileName, "audio");
        Response.Headers.CacheControl = "private, no-store";
        return result;
    }

    [HttpGet("media/artist-photo/{userId}")]
    public async Task<IActionResult> ArtistPhoto(string userId)
    {
        var viewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var fileName = await _context.ArtistProfiles.AsNoTracking()
            .Where(profile => profile.UserId == userId
                && (profile.UserId == viewerId || profile.Status == ArtistStatus.Approved))
            .Select(profile => profile.ProfilePhotoPath)
            .FirstOrDefaultAsync();

        return ServeFile(fileName, "profile-photos");
    }

    // Do not make the authenticated artist photo endpoint anonymous. A public
    // portrait is available only while this artist has a guest-eligible track.
    [AllowAnonymous, HttpGet("media/guest-artist/{userId}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GuestArtistPhoto(string userId, CancellationToken ct)
    {
        var file = await GuestDiscovery.Eligible(_context)
            .Where(t => t.UploaderId == userId)
            .Select(t => t.Uploader!.ArtistProfile!.ProfilePhotoPath)
            .FirstOrDefaultAsync(ct);
        return ServeFile(file, "profile-photos", noStore: true);
    }

    [AllowAnonymous, HttpGet("media/preview/{id:int}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Preview(int id, CancellationToken ct)
    {
        var song = await GuestDiscovery.Eligible(_context).Where(t => t.Id == id)
            .Select(t => new { t.AudioFilePath, t.DurationSeconds }).SingleOrDefaultAsync(ct);
        if (song == null) return NotFound();
        var clip = await GuestClips.ReadAsync(_env, song.AudioFilePath, song.DurationSeconds, ct);
        return clip == null ? NotFound() : File(clip, "audio/wav");
    }

    [AllowAnonymous]
    [HttpGet("media/cover/{id:int}")]
    public async Task<IActionResult> Cover(int id)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            var cover = await GuestDiscovery.Eligible(_context).Where(t => t.Id == id)
                .Select(t => t.CoverImagePath).SingleOrDefaultAsync(HttpContext.RequestAborted);
            return ServeFile(cover, "covers", noStore: true);
        }
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isAdmin = User.IsInRole(RoleNames.Admin);
        var fileName = await _context.Tracks.AsNoTracking()
            .Where(t => t.Id == id && (isAdmin || t.UploaderId == userId
                || (t.Visibility != TrackVisibility.Draft
                    && t.Uploader!.ArtistProfile != null
                    && t.Uploader.ArtistProfile.Status == ArtistStatus.Approved)))
            .Select(t => t.CoverImagePath)
            .FirstOrDefaultAsync();

        return ServeFile(fileName, "covers");
    }

    private IActionResult ServeFile(string? fileName, string folder, bool noStore = false)
    {
        if (string.IsNullOrEmpty(fileName)) return NotFound();

        var safeName = Path.GetFileName(fileName);
        var fullPath = Path.Combine(PrivateMediaStorage.Root(_env), folder, safeName);
        if (!System.IO.File.Exists(fullPath)) return NotFound();

        var contentType = Path.GetExtension(safeName).ToLowerInvariant() switch
        {
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".ogg" or ".oga" or ".opus" => "audio/ogg",
            ".m4a" => "audio/mp4",
            ".aac" => "audio/aac",
            ".flac" => "audio/flac",
            ".aiff" or ".aif" => "audio/aiff",
            ".wma" => "audio/x-ms-wma",
            ".amr" => "audio/amr",
            ".ape" => "audio/ape",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };

        Response.Headers.CacheControl = noStore ? "private, no-store" : "private, max-age=600";
        return PhysicalFile(fullPath, contentType, enableRangeProcessing: true);
    }
}

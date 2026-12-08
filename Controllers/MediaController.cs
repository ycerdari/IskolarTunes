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

    [HttpGet("media/audio/{id:int}")]
    public async Task<IActionResult> Audio(int id)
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
        return ServeFile(fileName, "audio");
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

    [AllowAnonymous]
    [HttpGet("media/cover/{id:int}")]
    public async Task<IActionResult> Cover(int id)
    {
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

    private IActionResult ServeFile(string? fileName, string folder)
    {
        if (string.IsNullOrEmpty(fileName)) return NotFound();

        var safeName = Path.GetFileName(fileName);
        var fullPath = Path.Combine(_env.ContentRootPath, "PrivateUploads", folder, safeName);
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

        Response.Headers.CacheControl = "private, max-age=600";
        return PhysicalFile(fullPath, contentType, enableRangeProcessing: true);
    }
}
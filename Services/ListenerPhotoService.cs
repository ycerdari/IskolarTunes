using System.Security.Cryptography;
using System.Text;
using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;

namespace IskolarTunes.Services;

public sealed class ListenerPhotoService(
    ApplicationDbContext db, IWebHostEnvironment environment, ILogger<ListenerPhotoService> logger)
{
    public const string Folder = "listener-photos";
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MaxDimension = 4096;
    public const int DisplayDimension = 512;

    // The stable, opaque filename avoids a schema change and never uses a client-supplied path.
    public static string FileName(string userId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId))) + ".png";

    private string PhotoPath(string userId) =>
        Path.Combine(environment.ContentRootPath, "PrivateUploads", Folder, FileName(userId));

    public bool HasPhoto(string userId) => File.Exists(PhotoPath(userId));

    public async Task<string?> GetVisiblePathAsync(string userId, string viewerId, CancellationToken ct = default)
    {
        if (userId.Length > 450 || !await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId, ct))
            return null;

        if (userId != viewerId && await db.UserSettings.AsNoTracking()
                .AnyAsync(s => s.UserId == userId && s.Key == "vis" && s.Value == "1", ct))
            return null;

        var path = PhotoPath(userId);
        return File.Exists(path) ? path : null;
    }

    // Null means success. Rejected uploads leave the current picture untouched.
    public async Task<string?> SaveAsync(string userId, IFormFile? photo, CancellationToken ct = default)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId, ct)) return "Your account could not be found.";
        if (photo is null || photo.Length == 0) return "Choose a square picture first.";
        if (photo.Length > MaxBytes) return "Choose a picture of 5 MB or smaller.";

        string? temporaryPath = null;
        try
        {
            using var stream = photo.OpenReadStream();
            var format = await Image.DetectFormatAsync(stream, ct);
            if (!format.FileExtensions.Any(e => e is "jpg" or "jpeg" or "png" or "webp"))
                return "Choose a JPG, PNG or WebP picture.";

            stream.Position = 0;
            var options = new DecoderOptions { MaxFrames = 1 };
            var info = await Image.IdentifyAsync(options, stream, ct);
            if (info.Width != info.Height) return "Choose a square picture with equal width and height (1:1).";
            if (info.Width > MaxDimension) return "Choose a square picture up to 4096 × 4096 pixels.";

            stream.Position = 0;
            using var image = await Image.LoadAsync(options, stream, ct);
            image.Mutate(x => x.AutoOrient());
            if (image.Width != image.Height) return "Choose a square picture with equal width and height (1:1).";
            if (image.Width > DisplayDimension)
                image.Mutate(x => x.Resize(DisplayDimension, DisplayDimension));

            var destination = PhotoPath(userId);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            temporaryPath = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            // Re-encode a single frame and discard embedded metadata before serving it.
            await image.SaveAsPngAsync(temporaryPath, new PngEncoder { SkipMetadata = true }, ct);
            File.Move(temporaryPath, destination, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is ImageFormatException or NotSupportedException)
        {
            return "This picture could not be read. Choose a valid JPG, PNG or WebP image.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not save a listener profile picture.");
            return "We could not save your picture. Please try again.";
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try { File.Delete(temporaryPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(ex, "Could not remove a temporary listener picture.");
                }
            }
        }
    }

    public async Task<string?> RemoveAsync(string userId, CancellationToken ct = default)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId, ct)) return "Your account could not be found.";
        try
        {
            File.Delete(PhotoPath(userId));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not remove a listener profile picture.");
            return "We could not remove your picture. Please try again.";
        }
    }
}

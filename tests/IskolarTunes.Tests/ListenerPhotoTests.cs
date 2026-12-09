using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;

namespace IskolarTunes.Tests;

public sealed class ListenerPhotoTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "iskolartunes-photo-tests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(1, "png", 1)]
    [InlineData(64, "jpeg", 64)]
    [InlineData(120, "webp", 120)]
    [InlineData(1024, "png", 512)]
    public async Task SquarePicturesAcceptDifferentSizesAndFormats(int size, string format, int storedSize)
    {
        await using var db = await NewDbAsync();
        var service = Service(db);
        using var bytes = await ImageBytesAsync(size, size, format);

        Assert.Null(await service.SaveAsync("owner", FormFile(bytes)));
        var path = await service.GetVisiblePathAsync("owner", "viewer");
        Assert.NotNull(path);
        using var saved = await Image.LoadAsync(path!);
        Assert.Equal(storedSize, saved.Width);
        Assert.Equal(storedSize, saved.Height);
        Assert.Equal("PNG", saved.Metadata.DecodedImageFormat!.Name);
        Assert.Single(saved.Frames);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path!)!));
    }

    [Fact]
    public async Task InvalidReplacementKeepsTheCurrentPicture()
    {
        await using var db = await NewDbAsync();
        var service = Service(db);
        using var square = await ImageBytesAsync(80, 80);
        Assert.Null(await service.SaveAsync("owner", FormFile(square)));
        var path = await service.GetVisiblePathAsync("owner", "owner");
        var before = await File.ReadAllBytesAsync(path!);

        using var rectangle = await ImageBytesAsync(80, 40);
        Assert.Contains("square", await service.SaveAsync("owner", FormFile(rectangle)));
        using var corrupt = new MemoryStream([0, 1, 2, 3]);
        Assert.NotNull(await service.SaveAsync("owner", FormFile(corrupt)));
        using var oversized = new MemoryStream(new byte[ListenerPhotoService.MaxBytes + 1]);
        Assert.Contains("5 MB", await service.SaveAsync("owner", FormFile(oversized)));

        Assert.Equal(before, await File.ReadAllBytesAsync(path!));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path!)!));
    }

    [Fact]
    public async Task ExcessiveDimensionsAreRejectedBeforeSaving()
    {
        await using var db = await NewDbAsync();
        using var bytes = await ImageBytesAsync(4097, 4097);
        var service = Service(db);

        Assert.Contains("4096", await service.SaveAsync("owner", FormFile(bytes)));
        Assert.False(service.HasPhoto("owner"));
    }

    [Fact]
    public async Task VisibilityAndAccountStatusProtectTheImageRoute()
    {
        await using var db = await NewDbAsync();
        var service = Service(db);
        using var bytes = await ImageBytesAsync(40, 40);
        Assert.Null(await service.SaveAsync("owner", FormFile(bytes)));
        Assert.NotNull(await service.GetVisiblePathAsync("owner", "viewer"));

        db.UserSettings.Add(new UserSetting { UserId = "owner", Key = "vis", Value = "1" });
        await db.SaveChangesAsync();
        Assert.Null(await service.GetVisiblePathAsync("owner", "viewer"));
        Assert.NotNull(await service.GetVisiblePathAsync("owner", "owner"));

        var owner = await db.Users.SingleAsync();
        owner.AdminSuspendedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.Null(await service.GetVisiblePathAsync("owner", "owner"));
        Assert.Null(await service.GetVisiblePathAsync("owner", "viewer"));
        Assert.NotNull(await service.RemoveAsync("owner"));
    }

    [Fact]
    public async Task RemovingOnePictureLeavesOtherPicturesAlone()
    {
        await using var db = await NewDbAsync();
        db.Users.Add(new ApplicationUser { Id = "other" });
        await db.SaveChangesAsync();
        var service = Service(db);
        using var bytes = await ImageBytesAsync(64, 64);
        Assert.Null(await service.SaveAsync("owner", FormFile(bytes)));
        bytes.Position = 0;
        Assert.Null(await service.SaveAsync("other", FormFile(bytes)));

        Assert.Null(await service.RemoveAsync("owner"));
        Assert.False(service.HasPhoto("owner"));
        Assert.True(service.HasPhoto("other"));
        Assert.Null(await service.RemoveAsync("owner"));
    }

    [Fact]
    public void StorageNamesCannotContainUserSuppliedPathSegments()
    {
        Assert.Matches("^[0-9A-F]{64}\\.png$", ListenerPhotoService.FileName("../../outside"));
        Assert.NotEqual(ListenerPhotoService.FileName("owner"), ListenerPhotoService.FileName("other"));
    }

    private static async Task<ApplicationDbContext> NewDbAsync()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Users.Add(new ApplicationUser { Id = "owner", FullName = "Listener" });
        await db.SaveChangesAsync();
        return db;
    }

    private ListenerPhotoService Service(ApplicationDbContext db) =>
        new(db, new TestEnvironment(root), NullLogger<ListenerPhotoService>.Instance);

    private static IFormFile FormFile(MemoryStream bytes) =>
        new FormFile(bytes, 0, bytes.Length, "photo", "picture.jpg");

    private static async Task<MemoryStream> ImageBytesAsync(int width, int height, string format = "png")
    {
        using var image = new Image<Rgba32>(width, height, Color.Maroon.ToPixel<Rgba32>());
        IImageEncoder encoder = format switch
        {
            "jpeg" => new JpegEncoder(),
            "webp" => new WebpEncoder(),
            _ => new PngEncoder()
        };
        var stream = new MemoryStream();
        await image.SaveAsync(stream, encoder);
        stream.Position = 0;
        return stream;
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private sealed class TestEnvironment(string root) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "IskolarTunes.Tests";
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = root;
        public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}

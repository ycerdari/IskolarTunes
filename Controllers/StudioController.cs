using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize(Policy = "AnyArtist"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class StudioController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly DedicationService _dedications;
    private readonly TrackMetadataService _trackMetadata;
    private readonly TrackUploadService _trackUploads;
    private readonly UserSettingsService _userSettings;
    private readonly NotificationService _notifications;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<StudioController> _logger;
    private readonly long _maxAudioBytes;

    private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
    private const long MaxImageBytes = 3 * 1024 * 1024;

    public StudioController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        DedicationService dedications,
        TrackMetadataService trackMetadata,
        TrackUploadService trackUploads,
        UserSettingsService userSettings,
        NotificationService notifications,
        IWebHostEnvironment env,
        IConfiguration configuration,
        ILogger<StudioController> logger)
    {
        _context = context;
        _userManager = userManager;
        _dedications = dedications;
        _trackMetadata = trackMetadata;
        _trackUploads = trackUploads;
        _userSettings = userSettings;
        _notifications = notifications;
        _env = env;
        _logger = logger;
        _maxAudioBytes = configuration.GetValue<long?>("Uploads:MaxBytes") ?? 30 * 1024 * 1024;
    }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var userId = _userManager.GetUserId(User);
        var artist = userId == null
            ? null
            : await _context.ArtistProfiles.AsNoTracking()
                .Where(profile => profile.UserId == userId)
                .Select(profile => new { profile.StageName, profile.Status })
                .SingleOrDefaultAsync();

        if (artist == null || artist.Status is not (ArtistStatus.Pending or ArtistStatus.Approved))
        {
            context.Result = new ForbidResult();
            return;
        }

        ViewData["ArtistStageName"] = artist.StageName;
        ViewData["ArtistStatusLabel"] = artist.Status == ArtistStatus.Pending ? "Pending review" : "Approved artist";
        ViewData["DraftOnly"] = artist.Status == ArtistStatus.Pending;
        await next();
    }

    [HttpGet("/studio")]
    public async Task<IActionResult> Index(int days = 7)
    {
        if (!ModelState.IsValid || days is not (7 or 28)) return BadRequest();
        var library = new StudioLibrary(_context, ArtistId);
        return View(await library.DashboardAsync(ViewData["ArtistStageName"]?.ToString() ?? string.Empty,
            days, DateTime.UtcNow, HttpContext.RequestAborted));
    }

    [HttpGet("/studio/tracks")]
    public async Task<IActionResult> Tracks(string? q = null, string? status = null, string? sort = null, int page = 1)
    {
        if (!ModelState.IsValid || q?.Length > 150 || page < 1) return BadRequest();
        return View(await new StudioLibrary(_context, ArtistId)
            .CatalogAsync(q, status, sort, page, HttpContext.RequestAborted));
    }

    [HttpGet("/studio/tracks/{id:int}/campus")]
    public async Task<IActionResult> CampusStory(int id)
    {
        var track = await FindOwnedTrackAsync(id);
        if (track == null) return NotFound();
        ViewData["TrackTitle"] = track.Title;
        return View(new CampusStoryForm
        {
            LandmarkCode = track.CampusLandmarkCode,
            Story = track.CampusStory
        });
    }

    [HttpPost("/studio/tracks/{id:int}/campus"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CampusStory(int id, CampusStoryForm form)
    {
        var track = await FindOwnedTrackAsync(id);
        if (track == null) return NotFound();
        form.NormalizeAndValidate(ModelState);
        if (!ModelState.IsValid)
        {
            ViewData["TrackTitle"] = track.Title;
            return View(form);
        }

        track.CampusLandmarkCode = form.LandmarkCode;
        track.CampusStory = form.Story;
        await _context.SaveChangesAsync();
        TempData["Success"] = form.LandmarkCode == null ? "Campus story removed." : "Campus story saved.";
        return RedirectToAction(nameof(Tracks));
    }

    [HttpGet("/studio/preview")]
    public async Task<IActionResult> Preview(string? search, int page = 1)
    {
        if (!ModelState.IsValid || search?.Length > 150 || page is < 1 or > 1000000) return BadRequest();
        const int size = StudioCatalog.Size;
        var normalizedSearch = search?.Trim() ?? string.Empty;
        var tracks = _context.Tracks.AsNoTracking().PublicTracks(await _userSettings.AllowsExplicitAsync(ArtistId));

        if (!string.IsNullOrEmpty(normalizedSearch))
        {
            tracks = tracks.Where(track => track.Title.Contains(normalizedSearch)
                || track.Uploader!.ArtistProfile!.StageName.Contains(normalizedSearch)
                || (track.Genre != null && track.Genre.Contains(normalizedSearch))
                || track.TrackGenres.Any(link => link.Genre.Name.Contains(normalizedSearch)
                    || (link.CustomName != null && link.CustomName.Contains(normalizedSearch))));
        }

        var rows = await tracks.OrderByDescending(t => t.UploadedAt).ThenByDescending(t => t.Id)
            .Skip((page - 1) * size).Take(size + 1).ForDisplay(ArtistId).ToListAsync(HttpContext.RequestAborted);
        return View(new StudioPreviewViewModel
        {
            Search = normalizedSearch, Page = page, HasMore = rows.Count > size,
            Tracks = rows.Take(size).ToList()
        });
    }

    [HttpPost("/studio/togglevisibility"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleVisibility(int id)
    {
        var track = await FindOwnedTrackAsync(id);
        if (track == null) return NotFound();

        var pending = ViewData["DraftOnly"] is true;
        if (track.Visibility == TrackVisibility.Public)
        {
            track.Visibility = TrackVisibility.Draft;
        }
        else
        {
            if (pending) return Forbid();
            track.Visibility = TrackVisibility.Public;
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        await SaveTrackAndPublicationAsync(track);
        await transaction.CommitAsync();
        TempData["Success"] = track.Visibility == TrackVisibility.Public ? "Track published." : "Track hidden.";
        return RedirectToAction(nameof(Tracks));
    }

    // The surrounding upload/edit transaction includes the first-publication claim and its notifications.
    private async Task SaveTrackAndPublicationAsync(Track track)
    {
        await _context.SaveChangesAsync();
        if (track.Visibility == TrackVisibility.Public && track.FirstPublishedAt == null)
        {
            await _notifications.AddFirstPublicationAsync(track.Id);
            await _context.SaveChangesAsync();
        }
    }

    private TrackRecovery Recovery => new(_context, TimeProvider.System, _dedications);
    private string ArtistId => _userManager.GetUserId(User)!;

    [HttpGet("/studio/trash")]
    public async Task<IActionResult> Trash(int pageNumber = 1)
    {
        const int size = 30;
        pageNumber = Math.Clamp(pageNumber, 1, 1000000);
        var rows = await Recovery.Trash(ArtistId).AsNoTracking()
            .OrderByDescending(t => t.OwnerDeletedAt).ThenByDescending(t => t.Id)
            .Skip((pageNumber - 1) * size).Take(size + 1).ToListAsync();
        ViewData["PageNumber"] = pageNumber;
        ViewData["More"] = rows.Count > size;
        ViewData["Cleanup"] = await _context.TrackMediaRemovals.AnyAsync(j => j.OwnerId == ArtistId);
        return View(rows.Take(size).ToList());
    }

    [HttpPost("/studio/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            if (!await Recovery.MoveAsync(ArtistId, id)) return NotFound();
            TempData["Success"] = "Moved to Trash. Restore it as a draft from My tracks → Trash.";
            return RedirectToAction(nameof(Tracks));
        }
        catch (DbUpdateConcurrencyException) { return Conflict("Track changed. Refresh My tracks."); }
    }

    [HttpPost("/studio/trash/restore"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(int id, long version)
    {
        try
        {
            if (!await Recovery.RestoreAsync(ArtistId, id, version)) return NotFound();
            TempData["Success"] = "Track restored as a draft. Review it before publishing.";
            return RedirectToAction(nameof(Tracks));
        }
        catch (DbUpdateConcurrencyException) { return Conflict("Track changed. Refresh Trash."); }
    }

    [HttpPost("/studio/trash/permanent"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePermanently(int id, long version, string? confirmation)
    {
        try
        {
            if (!await Recovery.PermanentlyDeleteAsync(ArtistId, id, version, confirmation))
            {
                TempData["Error"] = "Deletion was blocked. Check the confirmation, retention date and any pending reports.";
                return RedirectToAction(nameof(Trash));
            }
        }
        catch (DbUpdateConcurrencyException) { return Conflict("Track changed. Refresh Trash."); }

        TempData["Success"] = "Track permanently removed.";
        return await RetryCleanup();
    }

    [HttpPost("/studio/trash/cleanup"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryCleanup()
    {
        if (!await Recovery.CleanAsync(ArtistId, PrivateMediaStorage.Root(_env), _logger))
            TempData["Error"] = "Some files still need cleanup. Retry when storage is available.";
        return RedirectToAction(nameof(Trash));
    }

    [HttpGet("/studio/upload")]
    public async Task<IActionResult> Create()
    {
        var status = CurrentArtistStatus;
        var model = new TrackFormViewModel
        {
            Visibility = status == ArtistStatus.Pending ? TrackVisibility.Draft : TrackVisibility.Public
        };
        await PrepareUploadFormAsync(model);
        var ownerId = _userManager.GetUserId(User)!;
        var settings = await _userSettings.GetAllAsync(ownerId);
        model.IsExplicit = settings["expnew"] == "1";
        var defaultGenreIndex = int.Parse(settings["dgen"]);
        var defaultGenre = SettingsCatalog.Find("dgen")!.Options[defaultGenreIndex];
        var matchingGenre = model.AvailableGenres.FirstOrDefault(genre =>
            genre.Name.Equals(defaultGenre, StringComparison.OrdinalIgnoreCase));
        if (matchingGenre != null) model.GenreIds = [matchingGenre.Id];
        return View(model);
    }

    [HttpPost("/studio/upload"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TrackFormViewModel model)
    {
        var ownerId = _userManager.GetUserId(User)!;
        NormalizeUploadInput(model);
        await PrepareUploadFormAsync(model);
        var selectedRelease = await ValidateReleaseSelectionAsync(model, ownerId);
        var validation = _trackUploads.Validate(model, model.AvailableGenres, _maxAudioBytes, audioRequired: true);
        model.UploadErrors.AddRange(validation.Errors);
        if (model.CoverImage != null)
            await ValidateFileAsync(model.CoverImage, nameof(model.CoverImage), ImageExtensions, MaxImageBytes, "image");
        AddModelStateErrors(model);
        if (model.UploadErrors.Count > 0) return UploadErrors(model);

        var user = await _userManager.GetUserAsync(User);
        var visibility = CurrentArtistStatus == ArtistStatus.Pending ? TrackVisibility.Draft : model.Visibility;
        var now = DateTime.UtcNow;
        var track = new Track
        {
            Title = model.Title,
            Description = model.Description,
            FeaturedArtists = model.FeaturedArtists,
            College = Colleges.ForTrackMetadata(user?.College),
            Visibility = visibility,
            IsExplicit = model.IsExplicit,
            RightsConfirmed = true,
            RightsConfirmedAt = now,
            DurationSeconds = validation.DurationSeconds!.Value,
            FileFormat = validation.FileFormat!,
            OriginalFileName = Path.GetFileName(model.AudioFile!.FileName)[..Math.Min(Path.GetFileName(model.AudioFile.FileName).Length, 255)],
            UploaderId = ownerId
        };

        var genreResult = await _trackMetadata.ReplaceGenresAsync(track, BuildGenreSelections(model));
        if (!genreResult.Ok)
        {
            model.UploadErrors.Add(genreResult.Message!);
            return UploadErrors(model);
        }
        SetLegacyGenre(track, model);

        var savedFiles = new List<(string FileName, string Folder)>();
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            track.AudioFilePath = await SaveFileAsync(model.AudioFile, "audio");
            savedFiles.Add((track.AudioFilePath, "audio"));
            if (model.CoverImage != null)
            {
                track.CoverImagePath = await SaveFileAsync(model.CoverImage, "covers");
                savedFiles.Add((track.CoverImagePath, "covers"));
            }

            SetRelease(track, model, selectedRelease);
            _context.Tracks.Add(track);
            await SaveTrackAndPublicationAsync(track);
            await transaction.CommitAsync();
        }
        catch (Exception operationException)
        {
            CleanupFilesAfterFailure(savedFiles, operationException);
            throw;
        }

        TempData["UploadSuccess"] = SuccessMessage(track);
        TempData["PublicUpload"] = track.Visibility == TrackVisibility.Public;
        return UploadComplete();
    }

    [HttpGet("/studio/tracks/{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var track = await LoadTrackForEditingAsync(id);
        if (track == null) return NotFound();
        var model = CreateUploadViewModel(track);
        await PrepareUploadFormAsync(model);
        return View(model);
    }

    [HttpPost("/studio/tracks/{id:int}/edit"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, TrackFormViewModel model)
    {
        if (id != model.Id) return NotFound();
        var track = await LoadTrackForEditingAsync(id);
        if (track == null) return NotFound();

        NormalizeUploadInput(model);
        model.ExistingAudioPath = track.AudioFilePath;
        model.ExistingCoverPath = track.CoverImagePath;
        model.ExistingOriginalFileName = track.OriginalFileName;
        model.ExistingDurationSeconds = track.DurationSeconds;
        model.ExistingFileFormat = track.FileFormat;
        var ownerId = _userManager.GetUserId(User)!;
        await PrepareUploadFormAsync(model);
        var selectedRelease = await ValidateReleaseSelectionAsync(model, ownerId);
        var validation = _trackUploads.Validate(model, model.AvailableGenres, _maxAudioBytes, audioRequired: false);
        model.UploadErrors.AddRange(validation.Errors);
        if (model.CoverImage != null)
            await ValidateFileAsync(model.CoverImage, nameof(model.CoverImage), ImageExtensions, MaxImageBytes, "image");
        AddModelStateErrors(model);
        if (model.UploadErrors.Count > 0) return UploadErrors(model);

        var genreResult = await _trackMetadata.ReplaceGenresAsync(track, BuildGenreSelections(model));
        if (!genreResult.Ok)
        {
            model.UploadErrors.Add(genreResult.Message!);
            return UploadErrors(model);
        }

        var oldAudioFilePath = track.AudioFilePath;
        var oldCoverImagePath = track.CoverImagePath;
        var savedFiles = new List<(string FileName, string Folder)>();
        if (model.AudioFile != null && validation.DurationSeconds == null)
        {
            model.UploadErrors.Add("We couldn't read this file's length. Try another file.");
            return UploadErrors(model);
        }
        var user = await _userManager.GetUserAsync(User);
        var visibility = CurrentArtistStatus == ArtistStatus.Pending ? TrackVisibility.Draft : model.Visibility;
        var now = DateTime.UtcNow;
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            track.Title = model.Title;
            track.Description = model.Description;
            track.FeaturedArtists = model.FeaturedArtists;
            track.College = Colleges.ForTrackMetadata(user?.College);
            track.Visibility = visibility;
            track.IsExplicit = model.IsExplicit;
            track.RightsConfirmed = true;
            track.RightsConfirmedAt ??= now;
            SetLegacyGenre(track, model);

            if (model.AudioFile != null)
            {
                track.AudioFilePath = await SaveFileAsync(model.AudioFile, "audio");
                track.FileFormat = validation.FileFormat!;
                var originalFileName = Path.GetFileName(model.AudioFile.FileName);
                track.OriginalFileName = originalFileName[..Math.Min(originalFileName.Length, 255)];
                track.DurationSeconds = validation.DurationSeconds!.Value;
                savedFiles.Add((track.AudioFilePath, "audio"));
            }

            if (model.CoverImage != null)
            {
                track.CoverImagePath = await SaveFileAsync(model.CoverImage, "covers");
                savedFiles.Add((track.CoverImagePath, "covers"));
            }

            SetRelease(track, model, selectedRelease);
            await SaveTrackAndPublicationAsync(track);
            await transaction.CommitAsync();
        }
        catch (Exception operationException)
        {
            CleanupFilesAfterFailure(savedFiles, operationException);
            throw;
        }

        var allTracks = _context.Tracks.IgnoreQueryFilters();
        if (model.AudioFile != null && !await allTracks.AnyAsync(t => t.AudioFilePath == oldAudioFilePath))
            DeleteFile(oldAudioFilePath, "audio");
        if (model.CoverImage != null && oldCoverImagePath != null &&
            !await allTracks.AnyAsync(t => t.CoverImagePath == oldCoverImagePath))
            DeleteFile(oldCoverImagePath, "covers");
        TempData["UploadSuccess"] = SuccessMessage(track);
        TempData["PublicUpload"] = track.Visibility == TrackVisibility.Public;
        return UploadComplete();
    }

    private bool UploadJson => HttpContext?.Request.Headers["X-Studio-Upload"].ToString() == "1";

    private IActionResult UploadErrors(TrackFormViewModel model) =>
        UploadJson ? UnprocessableEntity(new { errors = model.UploadErrors }) : View(model);

    private IActionResult UploadComplete() =>
        UploadJson ? Json(new { redirect = Url.Action(nameof(Tracks)) }) : RedirectToAction(nameof(Tracks));

    private ArtistStatus CurrentArtistStatus => ViewData["DraftOnly"] is true ? ArtistStatus.Pending : ArtistStatus.Approved;

    private async Task<Track?> FindOwnedTrackAsync(int id)
    {
        var ownerId = _userManager.GetUserId(User);
        return await _context.Tracks.FirstOrDefaultAsync(track => track.Id == id && track.UploaderId == ownerId);
    }

    private async Task PrepareUploadFormAsync(TrackFormViewModel model)
    {
        model.AvailableGenres = await _context.Genres.AsNoTracking()
            .OrderBy(genre => genre.Id)
            .Select(genre => new TrackGenreOptionViewModel { Id = genre.Id, Name = genre.Name })
            .Take(60)
            .ToListAsync();
        var ownerId = _userManager.GetUserId(User)!;
        // Include the saved selection even if it sorts after the first page.
        model.AvailableReleases = await ReleaseOptions(ownerId, model.ExistingReleaseId)
            .Take(60).ToListAsync(HttpContext.RequestAborted);
        ViewData["MaxAudioBytes"] = _maxAudioBytes;
        ViewData["MaxCoverBytes"] = MaxImageBytes;
        ViewData["ReleaseTypes"] = Enum.GetValues<ReleaseType>();
        if (CurrentArtistStatus == ArtistStatus.Pending)
        {
            model.Visibility = TrackVisibility.Draft;
            ViewData["DraftOnly"] = true;
        }
    }

    private IQueryable<TrackReleaseOptionViewModel> ReleaseOptions(string owner, int? selected = null,
        ReleaseType? type = null, string? term = null)
    {
        var releases = _context.Releases.AsNoTracking().Where(r => r.OwnerId == owner);
        if (type.HasValue) releases = releases.Where(r => r.ReleaseType == type.Value);
        if (!string.IsNullOrEmpty(term)) releases = releases.Where(r => r.Title.Contains(term));
        return releases.OrderByDescending(r => r.Id == selected).ThenBy(r => r.Title).ThenBy(r => r.Id)
            .Select(r => new TrackReleaseOptionViewModel
            {
                Id = r.Id, Title = r.Title, ReleaseType = r.ReleaseType,
                CoverTrackId = r.Tracks.Where(t => t.UploaderId == owner && t.CoverImagePath != null
                    && t.Visibility == TrackVisibility.Public).OrderBy(t => t.Id).Select(t => (int?)t.Id).FirstOrDefault()
            });
    }

    [HttpGet("/studio/release-options")]
    public async Task<IActionResult> Releases(ReleaseType? type, string? q, int page = 1)
    {
        if (!ModelState.IsValid || type == null || !Enum.IsDefined(type.Value)
            || q?.Length > 80 || page is < 1 or > 1000000) return BadRequest();
        const int size = 20;
        var rows = await ReleaseOptions(ArtistId, type: type, term: q?.Trim())
            .Skip((page - 1) * size).Take(size + 1).ToListAsync(HttpContext.RequestAborted);
        return Json(new
        {
            more = rows.Count > size,
            items = rows.Take(size).Select(r => new
            {
                r.Id, r.Title,
                cover = r.CoverTrackId is int id ? Url.Action("Cover", "Media", new { id }) : null
            })
        });
    }

    private static void NormalizeUploadInput(TrackFormViewModel model)
    {
        model.Title = model.Title?.Trim() ?? string.Empty;
        model.FeaturedArtists = string.IsNullOrWhiteSpace(model.FeaturedArtists) ? null : model.FeaturedArtists.Trim();
        model.ReleaseTitle = string.IsNullOrWhiteSpace(model.ReleaseTitle) ? null : model.ReleaseTitle.Trim();
        model.CustomReleaseType = string.IsNullOrWhiteSpace(model.CustomReleaseType) ? null : model.CustomReleaseType.Trim();
        model.CustomGenreName = string.IsNullOrWhiteSpace(model.CustomGenreName) ? null : model.CustomGenreName.Trim();
        model.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
    }

    private void AddModelStateErrors(TrackFormViewModel model)
    {
        foreach (var error in ModelState.Values.SelectMany(value => value.Errors)
                     .Select(error => error.ErrorMessage)
                     .Where(message => !string.IsNullOrWhiteSpace(message)))
        {
            if (!model.UploadErrors.Contains(error, StringComparer.Ordinal))
                model.UploadErrors.Add(error);
        }
    }

    private static IReadOnlyCollection<TrackGenreSelection> BuildGenreSelections(TrackFormViewModel model)
    {
        var otherGenreId = model.AvailableGenres
            .FirstOrDefault(genre => genre.Name.Equals("Other", StringComparison.OrdinalIgnoreCase))?.Id;
        return model.GenreIds.Select(id => new TrackGenreSelection(
            id,
            id == otherGenreId ? model.CustomGenreName : null)).ToArray();
    }

    private static void SetLegacyGenre(Track track, TrackFormViewModel model)
    {
        var firstGenreId = model.GenreIds.FirstOrDefault();
        var firstGenre = model.AvailableGenres.FirstOrDefault(genre => genre.Id == firstGenreId);
        track.Genre = firstGenre == null
            ? null
            : firstGenre.Name.Equals("Other", StringComparison.OrdinalIgnoreCase)
                ? model.CustomGenreName ?? firstGenre.Name
                : firstGenre.Name;
    }

    private async Task<Release?> ValidateReleaseSelectionAsync(TrackFormViewModel model, string ownerId)
    {
        if (model.UseExistingRelease)
        {
            var release = model.ExistingReleaseId is int releaseId
                ? await _context.Releases.FirstOrDefaultAsync(item => item.Id == releaseId && item.OwnerId == ownerId)
                : null;
            if (release == null)
            {
                model.UploadErrors.Add("Choose an existing release from your artist account.");
                return null;
            }

            if (release.ReleaseType != model.ReleaseType)
            {
                model.UploadErrors.Add("Choose an existing release that matches the selected release type.");
                return null;
            }

            model.ReleaseTitle = release.Title;
            return release;
        }

        if (!string.IsNullOrWhiteSpace(model.ReleaseTitle))
        {
            var duplicate = await _context.Releases.AsNoTracking()
                .AnyAsync(item => item.OwnerId == ownerId
                    && item.Title == model.ReleaseTitle
                    && item.ReleaseType == model.ReleaseType);
            if (duplicate)
                model.UploadErrors.Add("This release already exists. Choose it from the existing releases list.");
        }

        return null;
    }

    private void SetRelease(Track track, TrackFormViewModel model, Release? selectedRelease)
    {
        if (model.UseExistingRelease)
        {
            track.Release = selectedRelease ?? throw new InvalidOperationException("The selected release was not validated.");
            return;
        }

        var release = new Release
        {
            OwnerId = track.UploaderId,
            Title = model.ReleaseTitle!,
            ReleaseType = model.ReleaseType,
            CustomTypeName = model.ReleaseType == ReleaseType.Others ? model.CustomReleaseType : null
        };
        _context.Releases.Add(release);
        track.Release = release;
    }

    private async Task<Track?> LoadTrackForEditingAsync(int id) => await _context.Tracks
        .Include(track => track.TrackGenres)
            .ThenInclude(link => link.Genre)
        .Include(track => track.Release)
        .FirstOrDefaultAsync(track => track.Id == id && track.UploaderId == _userManager.GetUserId(User));

    private static TrackFormViewModel CreateUploadViewModel(Track track) => new()
    {
        Id = track.Id,
        Title = track.Title,
        Genre = track.Genre,
        Description = track.Description,
        FeaturedArtists = track.FeaturedArtists,
        ReleaseTitle = track.Release?.Title,
        ReleaseType = track.Release?.ReleaseType ?? ReleaseType.Single,
        CustomReleaseType = track.Release?.CustomTypeName,
        UseExistingRelease = track.ReleaseId.HasValue,
        ExistingReleaseId = track.ReleaseId,
        Visibility = track.Visibility,
        IsExplicit = track.IsExplicit,
        RightsConfirmed = track.RightsConfirmed,
        GenreIds = track.TrackGenres.Select(link => link.GenreId).ToList(),
        CustomGenreName = track.TrackGenres
            .FirstOrDefault(link => link.Genre.Name.Equals("Other", StringComparison.OrdinalIgnoreCase))?.CustomName,
        ExistingAudioPath = track.AudioFilePath,
        ExistingCoverPath = track.CoverImagePath,
        ExistingOriginalFileName = track.OriginalFileName,
        ExistingDurationSeconds = track.DurationSeconds,
        ExistingFileFormat = track.FileFormat
    };

    private static string SuccessMessage(Track track) => track.Visibility == TrackVisibility.Public
        ? $"“{track.Title}” is live. It now shows in Browse and Search."
        : $"“{track.Title}” was saved but is not listed publicly.";

    private async Task ValidateFileAsync(IFormFile file, string field, string[] allowed, long maxBytes, string kind)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!allowed.Contains(extension))
        {
            ModelState.AddModelError(field, $"Allowed {kind} types: {string.Join(", ", allowed)}");
            return;
        }
        if (file.Length == 0)
        {
            ModelState.AddModelError(field, "The file is empty.");
            return;
        }
        if (file.Length > maxBytes)
        {
            ModelState.AddModelError(field, $"The {kind} file must be {maxBytes / (1024 * 1024)} MB or smaller.");
            return;
        }

        var header = new byte[12];
        int read;
        await using (var stream = file.OpenReadStream())
            read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);

        if (!HasValidSignature(extension, header, read))
            ModelState.AddModelError(field, $"This file does not look like a real {kind} file.");
    }

    private static bool HasValidSignature(string extension, byte[] header, int length)
    {
        if (length < 4) return false;
        bool Ascii(int offset, string value) =>
            length >= offset + value.Length && value.Select((character, index) => header[offset + index] == (byte)character).All(match => match);

        return extension switch
        {
            ".mp3" => (length >= 10 && Ascii(0, "ID3")) || (header[0] == 0xFF && (header[1] & 0xE0) == 0xE0),
            ".wav" => Ascii(0, "RIFF") && Ascii(8, "WAVE"),
            ".ogg" => Ascii(0, "OggS"),
            ".m4a" => Ascii(4, "ftyp"),
            ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                      && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".webp" => Ascii(0, "RIFF") && Ascii(8, "WEBP"),
            _ => false
        };
    }

    private async Task<string> SaveFileAsync(IFormFile file, string folder)
    {
        var folderPath = Path.Combine(PrivateMediaStorage.Root(_env), folder);
        Directory.CreateDirectory(folderPath);
        var fileName = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
        var fullPath = Path.Combine(folderPath, fileName);
        var created = false;
        try
        {
            await using (var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                await file.CopyToAsync(stream);
            }
            return fileName;
        }
        catch (Exception operationException)
        {
            if (created)
                CleanupFilesAfterFailure(new List<(string FileName, string Folder)> { (fileName, folder) }, operationException);
            throw;
        }
    }

    private void CleanupFilesAfterFailure(IEnumerable<(string FileName, string Folder)> files, Exception operationException)
    {
        var cleanupErrors = new List<Exception>();
        foreach (var (fileName, folder) in files)
        {
            try
            {
                DeleteFile(fileName, folder);
            }
            catch (Exception cleanupException)
            {
                cleanupErrors.Add(cleanupException);
            }
        }

        if (cleanupErrors.Count > 0)
            throw new AggregateException("The upload operation failed and cleanup of new media was incomplete.",
                new[] { operationException }.Concat(cleanupErrors));
    }

    private void DeleteFile(string? fileName, string folder)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return;
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName)) return;
        var fullPath = Path.Combine(PrivateMediaStorage.Root(_env), folder, safeName);
        try
        {
            System.IO.File.Delete(fullPath);
            if (folder == "audio")
                System.IO.File.Delete(Path.Combine(PrivateMediaStorage.Root(_env), "variants", AudioVariants.Name(safeName)));
        }
        catch (IOException exception)
        {
            _logger.LogWarning(exception, "Could not delete a track media file.");
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogWarning(exception, "Permission denied while deleting a track media file.");
        }
    }
}

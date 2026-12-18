using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IskolarTunes.Controllers;

[Authorize]
public class ArtistsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly FollowService _follows;
    private readonly ProfileService _profiles;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ArtistAccountService _artistAccounts;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserSettingsService _settings;

    public ArtistsController(
        ApplicationDbContext context,
        FollowService follows,
        ProfileService profiles,
        UserManager<ApplicationUser> userManager,
        ArtistAccountService artistAccounts,
        SignInManager<ApplicationUser> signInManager,
        UserSettingsService settings)
    {
        _context = context;
        _follows = follows;
        _profiles = profiles;
        _userManager = userManager;
        _artistAccounts = artistAccounts;
        _signInManager = signInManager;
        _settings = settings;
    }

    [AllowAnonymous, HttpGet("artists/{id}")]
    public async Task<IActionResult> Details(string id, int trackPage = 1, ReleaseType? releaseType = null, int releasePage = 1)
    {
        if (User.Identity?.IsAuthenticated != true)
            return await GuestDiscovery.Show(this, _context, "Artist", trackPage, artist: id);

        var artist = await _context.Users.AsNoTracking()
            .Where(u => u.Id == id && u.ArtistProfile != null
                && u.ArtistProfile.Status == ArtistStatus.Approved)
            .Select(u => new
            {
                u.Id,
                ProfileId = u.ArtistProfile!.Id,
                Name = u.ArtistProfile.StageName,
                u.ArtistProfile.IsVerified,
                u.ArtistProfile.PickReleaseId,
                HasProfilePhoto = u.ArtistProfile.ProfilePhotoPath != null
            })
            .FirstOrDefaultAsync();

        if (artist == null) return NotFound();

        var me = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var preference = await _settings.AllowsExplicitAsync(me);
        var allowExplicit = id == me || preference;
        var isSavedInLibrary = me.Length > 0 && await _context.LibrarySavedArtists
            .AnyAsync(item => item.UserId == me && item.ArtistProfileId == artist.ProfileId);
        var profile = await _profiles.GetPublicAsync(id, me);

        var songs = _context.Tracks.AsNoTracking().PublicTracks(allowExplicit).Where(track => track.UploaderId == id);
        var showPlays = profile?.ShowPlays ?? true;
        var monthStart = DateTime.UtcNow.AddDays(-30);
        var trackCount = await songs.CountAsync();
        var lastTrackPage = trackCount == 0 ? 1 : (trackCount - 1) / ArtistViewModel.TracksPerPage + 1;
        trackPage = Math.Clamp(trackPage, 1, lastTrackPage);
        var orderedTracks = songs.OrderByDescending(track => track.UploadedAt).ThenBy(track => track.Id)
            .Skip((trackPage - 1) * ArtistViewModel.TracksPerPage).Take(ArtistViewModel.TracksPerPage);
        var tracks = await Rows(orderedTracks, showPlays).ToListAsync();
        var popular = await Rows(songs.OrderByDescending(track => track.PlayCount).ThenBy(track => track.Id).Take(10), showPlays).ToListAsync();

        const int releasesPerPage = 12;
        var discography = ReleaseCatalog.ForArtist(_context, songs, id);
        var types = await discography.Select(r => r.ReleaseType).Distinct().OrderBy(type => type).ToListAsync();
        if (releaseType is { } selected && !types.Contains(selected)) releaseType = null;
        var filtered = releaseType == null ? discography : discography.Where(r => r.ReleaseType == releaseType);
        var releaseCount = await filtered.CountAsync();
        var lastReleasePage = Math.Max(1, (releaseCount + releasesPerPage - 1) / releasesPerPage);
        releasePage = Math.Clamp(releasePage, 1, lastReleasePage);
        var albums = await filtered.NewestFirst().Skip((releasePage - 1) * releasesPerPage)
            .Take(releasesPerPage).Sleeves(songs).ToListAsync();
        var spotlight = releaseType == null && releasePage == 1 ? albums.FirstOrDefault() : null;
        if (artist.PickReleaseId != null || spotlight == null)
            spotlight = await discography.OrderByDescending(r => r.Id == artist.PickReleaseId)
                .ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                .Sleeves(songs).FirstOrDefaultAsync();

        // Only feature public playlists containing a visible recording by this artist.
        var playlists = await _context.Playlists.AsNoTracking()
            .Where(p => p.IsPublic && p.PlaylistTracks.Any(link => songs.Any(t => t.Id == link.TrackId)))
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(6)
            .Select(p => new ArtistPlaylistCard(p.Id, p.Name, p.PlaylistTracks
                .Where(link => songs.Any(t => t.Id == link.TrackId && t.CoverImagePath != null))
                .OrderBy(link => link.Position).Select(link => (int?)link.TrackId).FirstOrDefault()))
            .ToListAsync();

        var genres = songs.Where(t => t.Genre != null && t.Genre != "Other").Select(t => t.Genre);
        var others = _context.Tracks.AsNoTracking().PublicTracks(preference)
            .Where(t => t.UploaderId != id && t.Genre != null && genres.Contains(t.Genre));
        var related = await _context.ArtistProfiles.AsNoTracking()
            .Where(a => a.Status == ArtistStatus.Approved && others.Any(t => t.UploaderId == a.UserId))
            .OrderBy(a => a.StageName).ThenBy(a => a.Id).Take(6)
            .Select(a => new RelatedArtistCard(a.UserId, a.StageName, a.ProfilePhotoPath != null)).ToListAsync();

        var vm = new ArtistViewModel
        {
            Id = artist.Id,
            Name = artist.Name,
            College = profile?.College,
            HasProfilePhoto = artist.HasProfilePhoto,
            IsMe = artist.Id == me,
            ArtistProfileId = artist.ProfileId,
            IsSavedInLibrary = isSavedInLibrary,
            Profile = profile,
            Tracks = tracks,
            AllowsFollows = await _follows.AllowsFollowsAsync(id),
            IsFollowing = await _follows.Following(me).AnyAsync(follow => follow.ArtistProfileId == artist.ProfileId),
            FollowerCount = await _context.Follows.CountAsync(follow => follow.ArtistProfileId == artist.ProfileId),
            MonthlyListeners = await songs.SelectMany(track => track.Plays)
                .Where(play => play.PlayedAt >= monthStart && play.User != null
                    && play.User.AdminArchivedAt == null && play.User.AdminSuspendedAt == null)
                .Select(play => play.UserId).Distinct().CountAsync(),
            TrackCount = trackCount,
            TrackPage = trackPage,
            LastTrackPage = lastTrackPage,
            TotalPlays = showPlays ? await songs.SumAsync(track => (int?)track.PlayCount) ?? 0 : 0,
            TotalLikes = await songs.SelectMany(track => track.Likes).CountAsync(),
            Popular = popular,
            IsVerified = artist.IsVerified,
            Albums = albums,
            AvailableTypes = types,
            ReleaseFilter = releaseType,
            ReleasePage = releasePage,
            LastReleasePage = lastReleasePage,
            Spotlight = spotlight,
            IsArtistPick = spotlight != null && spotlight.Id == artist.PickReleaseId,
            FeaturedOn = playlists,
            Related = related
        };

        return View(vm);
    }

    [HttpPost("artists/follow"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Follow(int artistProfileId, bool? following)
    {
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (me is null) return Challenge();
        if (!ModelState.IsValid || !following.HasValue || artistProfileId <= 0) return BadRequest();

        var result = await _follows.SetAsync(me, artistProfileId, following.Value);
        var wantsJson = Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);
        if (!result.Ok)
        {
            if (wantsJson)
                return StatusCode(result.Missing ? 404 : 400, new { ok = false, message = result.Error, data = new { } });
            return result.Missing ? NotFound() : BadRequest(result.Error);
        }
        if (wantsJson)
        {
            var count = await _context.Follows.CountAsync(follow => follow.ArtistProfileId == artistProfileId);
            return Json(new { ok = true, message = "", data = new { following = result.Following, count } });
        }

        var artistId = await _context.ArtistProfiles.Where(profile => profile.Id == artistProfileId)
            .Select(profile => profile.UserId).SingleOrDefaultAsync();
        return artistId == null ? NotFound() : RedirectToAction(nameof(Details), new { id = artistId });
    }

    private static IQueryable<ArtistTrackViewModel> Rows(IQueryable<Track> songs, bool showPlays) =>
        songs.Select(track => new ArtistTrackViewModel
        {
            Id = track.Id,
            Title = track.Title,
            Genre = track.Genre,
            College = track.College,
            DurationSeconds = track.DurationSeconds,
            HasCover = track.CoverImagePath != null,
            PlayCount = showPlays ? track.PlayCount : 0,
            LikeCount = track.Likes.Count()
        });

    [HttpGet("artists/become")]
    public async Task<IActionResult> Become()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var status = await _artistAccounts.GetStatusAsync(user.Id);
        if (status == ArtistStatus.Approved) return LocalRedirect("/studio");
        if (status is ArtistStatus.Pending or ArtistStatus.Rejected or ArtistStatus.Deactivated)
            return RedirectToPage("/Account/ArtistPending", new { area = "Identity" });
        if (status != null) return Forbid();

        var collegeChoice = user.College == null
            ? string.Empty
            : Colleges.Choices.Contains(user.College, StringComparer.Ordinal) ? user.College : Colleges.Other;
        ViewBag.Colleges = ArtistCollegeChoices(collegeChoice);
        return View(new ArtistBecomeViewModel
        {
            StageName = user.FullName,
            College = collegeChoice,
            CollegeOther = collegeChoice == Colleges.Other ? user.College : null
        });
    }

    [HttpPost("artists/become"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Become(ArtistBecomeViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var status = await _artistAccounts.GetStatusAsync(user.Id);
        if (status == ArtistStatus.Approved) return LocalRedirect("/studio");
        if (status is ArtistStatus.Pending or ArtistStatus.Rejected or ArtistStatus.Deactivated)
            return RedirectToPage("/Account/ArtistPending", new { area = "Identity" });
        if (status != null) return Forbid();

        model.StageName = model.StageName?.Trim() ?? string.Empty;
        model.CollegeOther = model.CollegeOther?.Trim();
        if (!Colleges.ArtistRegistrationChoices.Contains(model.College, StringComparer.Ordinal))
            ModelState.AddModelError(nameof(model.College), "Choose a valid college or department.");
        else if (model.College == Colleges.Other && string.IsNullOrWhiteSpace(model.CollegeOther))
            ModelState.AddModelError(nameof(model.CollegeOther), "Enter the name of your college or department.");
        model.ValidateEvidence(ModelState, "");

        ViewBag.Colleges = ArtistCollegeChoices(model.College);
        if (!ModelState.IsValid) return View(model);

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var roleResult = await _userManager.AddToRoleAsync(user, RoleNames.Artist);
        if (!roleResult.Succeeded)
        {
            await transaction.RollbackAsync();
            foreach (var error in roleResult.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        var profileResult = await _artistAccounts.CreatePendingProfileAsync(user.Id, model.StageName, model);
        if (!profileResult.Ok)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(nameof(model.StageName), profileResult.Message!);
            return View(model);
        }

        user.College = model.College switch
        {
            Colleges.None => null,
            Colleges.Other => model.CollegeOther,
            _ => model.College
        };
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            await transaction.RollbackAsync();
            foreach (var error in updateResult.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        await transaction.CommitAsync();
        await _signInManager.RefreshSignInAsync(user);   // puts the Artist role into the cookie
        return RedirectToPage("/Account/ArtistPending", new { area = "Identity" });
    }

    private static IReadOnlyList<SelectListItem> ArtistCollegeChoices(string? selected = null) =>
        new[] { new SelectListItem("Select your college or department", string.Empty, string.IsNullOrEmpty(selected)) }
            .Concat(Colleges.ArtistRegistrationChoices.Select(college =>
                new SelectListItem(college, college, college == selected)))
            .ToArray();
}

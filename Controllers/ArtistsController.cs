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

    [HttpGet("artists/{id}")]
    public async Task<IActionResult> Details(string id, int trackPage = 1)
    {
        var artist = await _context.Users.AsNoTracking()
            .Where(u => u.Id == id && u.ArtistProfile != null
                && u.ArtistProfile.Status == ArtistStatus.Approved)
            .Select(u => new
            {
                u.Id,
                ProfileId = u.ArtistProfile!.Id,
                Name = u.ArtistProfile.StageName,
                HasProfilePhoto = u.ArtistProfile.ProfilePhotoPath != null
            })
            .FirstOrDefaultAsync();

        if (artist == null) return NotFound();

        var me = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var allowExplicit = id == me || await _settings.AllowsExplicitAsync(me);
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
            Albums = await _context.Releases.AsNoTracking()
                .Where(release => release.OwnerId == id && songs.Any(track => track.ReleaseId == release.Id))
                .OrderByDescending(release => release.Year).ThenBy(release => release.Title).ThenBy(release => release.Id)
                .Take(60).Select(release => new ArtistReleaseViewModel(
                    release.Id, release.Title, release.Year,
                    songs.Where(track => track.ReleaseId == release.Id && track.CoverImagePath != null)
                        .OrderBy(track => track.Id).Select(track => (int?)track.Id).FirstOrDefault(),
                    release.ReleaseType))
                .ToListAsync()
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
        if (status is ArtistStatus.Pending or ArtistStatus.Deactivated)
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
        if (status is ArtistStatus.Pending or ArtistStatus.Deactivated)
            return RedirectToPage("/Account/ArtistPending", new { area = "Identity" });
        if (status != null) return Forbid();

        model.StageName = model.StageName?.Trim() ?? string.Empty;
        model.CollegeOther = model.CollegeOther?.Trim();
        if (!Colleges.ArtistRegistrationChoices.Contains(model.College, StringComparer.Ordinal))
            ModelState.AddModelError(nameof(model.College), "Choose a valid college or department.");
        else if (model.College == Colleges.Other && string.IsNullOrWhiteSpace(model.CollegeOther))
            ModelState.AddModelError(nameof(model.CollegeOther), "Enter the name of your college or department.");
        if (!model.RightsConfirmed)
            ModelState.AddModelError(nameof(model.RightsConfirmed), "Confirm that you own the rights to the music you upload.");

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

        var profileResult = await _artistAccounts.CreatePendingProfileAsync(user.Id, model.StageName);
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

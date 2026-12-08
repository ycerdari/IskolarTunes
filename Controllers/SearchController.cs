using System.Security.Claims;
using IskolarTunes.Services;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
namespace IskolarTunes.Controllers;

[Authorize]
[Route("search")]
public sealed class SearchController : Controller
{
    private const int ResultLimit = 50;
    private readonly ApplicationDbContext _context;
    private readonly UserSettingsService _settings;

    public SearchController(ApplicationDbContext context, UserSettingsService settings)
    {
        _context = context;
        _settings = settings;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string type = "all", string sort = "popular")
    {
        q = q?.Trim();
        if (string.IsNullOrEmpty(q)) return RedirectToAction("Index", "Home");

        var supportedTypes = new[] { "all", "songs", "albums", "artists", "playlists", "genres" };
        var supportedSorts = new[] { "popular", "newest", "title" };
        if (!supportedTypes.Contains(type, StringComparer.OrdinalIgnoreCase)
            || !supportedSorts.Contains(sort, StringComparer.OrdinalIgnoreCase)) return BadRequest();
        type = type.ToLowerInvariant();
        sort = sort.ToLowerInvariant();
        if (type == "genres" && sort == "newest") sort = "popular";

        var model = new SearchResultsViewModel { Query = q, Type = type, Sort = sort };
        var pattern = $"%{EscapeLikePattern(q)}%";
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var allowExplicit = await _settings.AllowsExplicitAsync(userId);

        if (type is "all" or "songs")
        {
            var releaseTypes = Enum.GetValues<ReleaseType>()
                .Where(value => value.ToString().Contains(q, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            var tracks = _context.Tracks.AsNoTracking().PublicTracks(allowExplicit)
                .Where(track => EF.Functions.Like(track.Title, pattern, "\\")
                    || EF.Functions.Like(track.Genre ?? string.Empty, pattern, "\\")
                    || track.TrackGenres.Any(link => EF.Functions.Like(link.Genre.Name, pattern, "\\")
                        || (link.CustomName != null && EF.Functions.Like(link.CustomName, pattern, "\\")))
                    || EF.Functions.Like(track.College, pattern, "\\")
                    || EF.Functions.Like(track.Uploader!.ArtistProfile!.StageName, pattern, "\\")
                    || (track.Release != null && (
                        EF.Functions.Like(track.Release.Title, pattern, "\\")
                        || EF.Functions.Like(track.Release.CustomTypeName ?? string.Empty, pattern, "\\")
                        || releaseTypes.Contains(track.Release.ReleaseType))));
            tracks = sort switch
            {
                "newest" => tracks.OrderByDescending(track => track.UploadedAt).ThenBy(track => track.Id),
                "title" => tracks.OrderBy(track => track.Title).ThenBy(track => track.Id),
                _ => tracks.OrderByDescending(track => track.PlayCount)
                    .ThenByDescending(track => track.UploadedAt).ThenBy(track => track.Id)
            };

            model.Songs = await tracks.Take(ResultLimit).Select(track => new SearchTrackResultViewModel
            {
                Id = track.Id,
                Title = track.Title,
                ArtistId = track.UploaderId,
                ArtistName = track.Uploader!.ArtistProfile!.StageName,
                College = track.College,
                DurationSeconds = track.DurationSeconds,
                Genre = track.Genre,
                HasCover = track.CoverImagePath != null,
                PlayCount = track.PlayCount,
                LikeCount = track.Likes.Count(),
                LikedByMe = userId != null && track.Likes.Any(like => like.UserId == userId)
            }).ToListAsync();
        }

        if (type is "all" or "albums")
        {
            var releases = _context.Releases.AsNoTracking()
                .Where(release => release.Owner!.ArtistProfile != null
                    && release.Owner.ArtistProfile.Status == ArtistStatus.Approved
                    && release.Tracks.Any(track => track.Visibility == TrackVisibility.Public
                        && (allowExplicit || !track.IsExplicit)
                        && track.Uploader!.ArtistProfile != null
                        && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)
                    && (EF.Functions.Like(release.Title, pattern, "\\")
                        || EF.Functions.Like(release.Owner.ArtistProfile.StageName, pattern, "\\")));
            releases = sort switch
            {
                "title" => releases.OrderBy(release => release.Title).ThenBy(release => release.Id),
                "popular" => releases.OrderByDescending(release => release.Tracks
                    .Where(track => track.Visibility == TrackVisibility.Public
                        && track.Uploader!.ArtistProfile!.Status == ArtistStatus.Approved)
                    .Sum(track => (int?)track.PlayCount) ?? 0).ThenBy(release => release.Title),
                _ => releases.OrderByDescending(release => release.Year).ThenBy(release => release.Title)
            };

            model.Releases = await releases.Take(ResultLimit).Select(release => new SearchReleaseResultViewModel
            {
                Id = release.Id,
                Title = release.Title,
                Type = release.ReleaseType,
                Year = release.Year,
                ArtistId = release.OwnerId,
                ArtistName = release.Owner!.ArtistProfile!.StageName
            }).ToListAsync();
        }

        if (type is "all" or "artists")
        {
            var artists = _context.ArtistProfiles.AsNoTracking()
                .Where(artist => artist.Status == ArtistStatus.Approved
                    && (EF.Functions.Like(artist.StageName, pattern, "\\")
                        || ((artist.User.PublicFields & ProfileField.College) != ProfileField.None
                            && EF.Functions.Like(artist.User.College ?? string.Empty, pattern, "\\"))));
            artists = sort switch
            {
                "title" => artists.OrderBy(artist => artist.StageName).ThenBy(artist => artist.UserId),
                "newest" => artists.OrderByDescending(artist => artist.CreatedAt).ThenBy(artist => artist.StageName),
                _ => artists.OrderByDescending(artist => _context.Tracks
                    .Where(track => track.UploaderId == artist.UserId
                        && track.Visibility == TrackVisibility.Public
                        && track.Uploader!.ArtistProfile!.Status == ArtistStatus.Approved)
                    .Sum(track => (int?)track.PlayCount) ?? 0).ThenBy(artist => artist.StageName)
            };
            model.Artists = await artists.Take(ResultLimit)
                .Select(artist => new SearchArtistResultViewModel
                {
                    UserId = artist.UserId,
                    StageName = artist.StageName,
                    College = (artist.User.PublicFields & ProfileField.College) != ProfileField.None
                        ? artist.User.College
                        : null
                })
                .ToListAsync();
        }

        if (type is "all" or "playlists")
        {
            var playlists = _context.Playlists.AsNoTracking()
                .Where(playlist => playlist.IsPublic
                    && (EF.Functions.Like(playlist.Name, pattern, "\\")
                        || (playlist.Owner!.ArtistProfile != null
                            && playlist.Owner.ArtistProfile.Status == ArtistStatus.Approved
                            && EF.Functions.Like(playlist.Owner.ArtistProfile.StageName, pattern, "\\"))
                        || ((playlist.Owner!.ArtistProfile == null
                                || playlist.Owner.ArtistProfile.Status != ArtistStatus.Approved)
                            && (((playlist.Owner.PublicFields & ProfileField.FullName) != ProfileField.None
                                    && EF.Functions.Like(playlist.Owner.FullName, pattern, "\\"))
                                || ((playlist.Owner.PublicFields & ProfileField.FullName) == ProfileField.None
                                    && EF.Functions.Like("Listener", pattern, "\\"))))));
            playlists = sort switch
            {
                "title" => playlists.OrderBy(playlist => playlist.Name).ThenBy(playlist => playlist.Id),
                "popular" => playlists.OrderByDescending(playlist => playlist.PlaylistTracks
                    .Where(item => item.Track != null
                        && item.Track.Visibility == TrackVisibility.Public
                        && item.Track.Uploader!.ArtistProfile!.Status == ArtistStatus.Approved)
                    .Sum(item => (int?)item.Track!.PlayCount) ?? 0).ThenBy(playlist => playlist.Name),
                _ => playlists.OrderByDescending(playlist => playlist.CreatedAt).ThenBy(playlist => playlist.Name)
            };
            model.Playlists = await playlists.Take(ResultLimit)
                .Select(playlist => new SearchPlaylistResultViewModel
                {
                    Id = playlist.Id,
                    Name = playlist.Name,
                    CreatorName = playlist.Owner!.ArtistProfile != null
                        && playlist.Owner.ArtistProfile.Status == ArtistStatus.Approved
                            ? EF.Functions.Collate(playlist.Owner.ArtistProfile.StageName, "Latin1_General_100_CI_AS")
                            : (playlist.Owner.PublicFields & ProfileField.FullName) != ProfileField.None
                                ? EF.Functions.Collate(playlist.Owner.FullName, "Latin1_General_100_CI_AS")
                                : EF.Functions.Collate("Listener", "Latin1_General_100_CI_AS"),
                    TrackCount = playlist.PlaylistTracks.Count(item => item.Track != null
                        && item.Track.Visibility == TrackVisibility.Public
                        && (allowExplicit || !item.Track.IsExplicit)
                        && item.Track.Uploader!.ArtistProfile != null
                        && item.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)
                })
                .ToListAsync();
        }

        if (type is "all" or "genres")
        {
            var genres = _context.Genres.AsNoTracking()
                .Where(genre => EF.Functions.Like(genre.Name, pattern, "\\"));
            genres = sort == "popular"
                ? genres.OrderByDescending(genre => _context.Tracks.Count(track =>
                    (track.Genre == genre.Name || track.TrackGenres.Any(trackGenre => trackGenre.GenreId == genre.Id))
                    && track.Visibility == TrackVisibility.Public
                    && track.Uploader!.ArtistProfile!.Status == ArtistStatus.Approved))
                    .ThenBy(genre => genre.Name)
                : genres.OrderBy(genre => genre.Name);

            model.Genres = await genres.Take(ResultLimit)
                .Select(genre => new SearchGenreResultViewModel { Name = genre.Name })
                .ToListAsync();
        }

        model.TotalCount = model.Songs.Count + model.Releases.Count + model.Artists.Count
            + model.Playlists.Count + model.Genres.Count;
        ViewData["Title"] = $"Results for {q}";
        return View(model);
    }

    [HttpGet("history")]
    public IActionResult History()
    {
        ViewData["Title"] = "Search history";
        return View();
    }

    private static string EscapeLikePattern(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal)
        .Replace("[", "\\[", StringComparison.Ordinal);
}

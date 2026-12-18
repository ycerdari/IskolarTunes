using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.Security.Claims;

namespace IskolarTunes.Controllers
{
    public class HomeController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserSettingsService _settings;

        public HomeController(ApplicationDbContext context, UserSettingsService settings)
        {
            _context = context;
            _settings = settings;
        }

        public async Task<IActionResult> Index(string? college, string? genre)
        {
            var vm = new HomeViewModel();

            // Guests only see the hero; track data stays behind login.
            if (User.Identity?.IsAuthenticated != true) return View(vm);

            if (college != null && !Colleges.Filters.Contains(college)) college = null;
            genre = string.IsNullOrWhiteSpace(genre) ? null : genre.Trim();
            if (genre != null && genre.Length > 100) genre = null;
            vm.College = college;
            vm.Genre = genre;

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var prefs = await _settings.GetAllAsync(userId!);
            var allowExplicit = prefs["expl"] != "0";
            var since = DateTime.UtcNow.AddDays(-7);
            var all = _context.Tracks.AsNoTracking().PublicTracks(allowExplicit);

            vm.Latest = await Project(all.OrderByDescending(t => t.UploadedAt).ThenByDescending(t => t.Id).Take(10), userId, since)
                .ToListAsync();

            if (vm.Filtered)
            {
                var shelf = all;
                if (college != null) shelf = shelf.Where(t => t.College == college);
                if (genre != null)
                    shelf = shelf.Where(t => t.Genre == genre
                        || t.TrackGenres.Any(l => l.Genre.Name == genre || l.CustomName == genre));

                vm.Shelf = await Project(shelf.OrderByDescending(t => t.UploadedAt).Take(10), userId, since)
                    .ToListAsync();
            }
            else
            {
                vm.Shelf = vm.Latest;
            }

            var weekly = all.Where(track => track.Plays.Any(play => play.PlayedAt >= since));

            vm.Spotlight = await Project(weekly, userId, since)
                .OrderByDescending(track => track.WeeklyPlays)
                .ThenByDescending(track => track.LikeCount)
                .ThenBy(track => track.Id)
                .FirstOrDefaultAsync() ?? vm.Latest.FirstOrDefault();

            vm.FairRotationEnabled = prefs["fair"] == "1";
            if (!vm.FairRotationEnabled)
            {
                vm.Trending = await Project(weekly, userId, since)
                    .OrderByDescending(track => track.WeeklyPlays)
                    .ThenByDescending(track => track.LikeCount)
                    .ThenBy(track => track.Id)
                    .Take(5)
                    .ToListAsync();
            }
            else
            {
                var pickedIds = (await FairRotation.PickAsync(all, DateTime.UtcNow))
                    .Take(FairRotation.HomeLimit).ToArray();
                var picked = await Project(all.Where(track => pickedIds.Contains(track.Id)), userId, since).ToListAsync();
                var byId = picked.ToDictionary(track => track.Id);
                vm.Trending = pickedIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
            }

            vm.Genres = await _context.TrackGenres.AsNoTracking()
                .Where(tg => tg.Track.Visibility == TrackVisibility.Public
                    && (allowExplicit || !tg.Track.IsExplicit)
                    && tg.Track.Uploader!.ArtistProfile != null
                    && tg.Track.Uploader.ArtistProfile.Status == ArtistStatus.Approved)
                .GroupBy(tg => tg.Genre.Name)
                .Select(g => new HomeGenreViewModel { Name = g.Key, Count = g.Count() })
                .OrderByDescending(g => g.Count).ThenBy(g => g.Name)
                .Take(8).ToListAsync();

            return View(vm);
        }

        private static IQueryable<HomeTrackViewModel> Project(IQueryable<Track> query, string? userId, DateTime since) =>
            query.Select(t => new HomeTrackViewModel
            {
                Id = t.Id,
                Title = t.Title,
                ArtistId = t.UploaderId,
                ArtistName = t.Uploader!.ArtistProfile!.StageName,
                College = t.College,
                DurationSeconds = t.DurationSeconds,
                Genre = t.Genre,
                HasCover = t.CoverImagePath != null,
                WeeklyPlays = t.Plays.Count(p => p.PlayedAt >= since),
                LikeCount = t.Likes.Count(),
                LikedByMe = t.Likes.Any(l => l.UserId == userId)
            });

        [HttpPost("copyright"), ValidateAntiForgeryToken]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("copyright")]
        public async Task<IActionResult> Copyright(string? work, string? email)
        {
            work = work?.Trim();
            email = email?.Trim();
            if (string.IsNullOrEmpty(work) || work.Length > 170 || string.IsNullOrEmpty(email)
                || email.Length > 100 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
                return BadRequest("Enter a track reference and a valid reply email.");
            // An unverified notice never changes a track or establishes ownership.
            _context.TakedownReports.Add(new TakedownReport { Reason = $"[Copyright inquiry] {email} — {work}" });
            await _context.SaveChangesAsync();
            TempData["CopyrightReceived"] = "Your inquiry has been sent to the review team.";
            return RedirectToAction(nameof(Privacy));
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        [Route("Home/Status/{code:int}")]
        public IActionResult Status(int code)
        {
            ViewData["Code"] = code;
            return View();
        }
    }
}
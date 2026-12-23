using System.Security.Claims;
using IskolarTunes.Services;
using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("campus")]
public sealed class CampusController(ApplicationDbContext context, UserSettingsService settings) : Controller
{
    private const int PageSize = 24;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? landmark, int songPage = 1, CancellationToken cancellationToken = default)
    {
        var selected = landmark == null ? CampusLandmarks.All[0] : CampusLandmarks.Find(landmark);
        if (selected == null) return NotFound();

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var allowExplicit = await settings.AllowsExplicitAsync(userId, cancellationToken);
        var available = context.Tracks.AsNoTracking().PublicTracks(allowExplicit)
            .Where(track => track.CampusLandmarkCode != null && track.CampusStory != null && track.CampusStory != "");
        var counts = await available.GroupBy(track => track.CampusLandmarkCode!)
            .Select(group => new { Code = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Code, group => group.Count, cancellationToken);
        var stops = CampusLandmarks.All.Select(stop => new CampusStopViewModel(stop, counts.GetValueOrDefault(stop.Code))).ToArray();
        var pageCount = Math.Max(1, (int)Math.Ceiling(counts.GetValueOrDefault(selected.Code) / (double)PageSize));
        var page = Math.Clamp(songPage, 1, pageCount);
        var tracks = await available.Where(track => track.CampusLandmarkCode == selected.Code)
            .Include(track => track.Uploader!).ThenInclude(user => user.ArtistProfile)
            .OrderByDescending(track => track.UploadedAt).ThenByDescending(track => track.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);

        return View(new CampusSoundscapeViewModel { Stops = stops, Selected = selected, Tracks = tracks, Page = page, PageCount = pageCount });
    }
}

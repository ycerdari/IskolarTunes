using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("music-passport")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MusicPassportController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();

        var prefs = await settings.GetAllAsync(userId);
        var allowExplicit = await settings.AllowsExplicitAsync(userId, cancellationToken);
        var discoveries = await MusicPassport.Discoveries(db, userId, allowExplicit).ToListAsync(cancellationToken);
        var suggestions = await MusicPassport.Suggestions(db, userId, allowExplicit)
            .ToDictionaryAsync(t => t.College, cancellationToken);
        var stops = MusicPassport.BuildStamps(discoveries)
            .Select(stamp => new PassportStop(stamp, suggestions.GetValueOrDefault(stamp.College)))
            .ToArray();
        return View(new MusicPassportViewModel(stops,
            discoveries.Select(x => x.ArtistId).Distinct(StringComparer.Ordinal).Count(), prefs["priv"] == "1"));
    }
}

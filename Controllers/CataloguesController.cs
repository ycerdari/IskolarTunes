using System.Security.Claims;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("catalogues")]
public sealed class CataloguesController(CatalogueService catalogue, IskolarTunes.Data.ApplicationDbContext db) : Controller
{
    [AllowAnonymous, HttpGet("")]
    public async Task<IActionResult> Index(int artistPage = 1, string? genre = null, string? college = null, bool artists = false)
    {
        if (User.Identity?.IsAuthenticated != true)
            return await GuestDiscovery.Show(this, db, artists ? "Artists to discover" : "Browse",
                artistPage, genre: genre, browse: true, college: college, artistsOnly: artists);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();
        return View(await catalogue.GetAsync(userId, artistPage));
    }
}

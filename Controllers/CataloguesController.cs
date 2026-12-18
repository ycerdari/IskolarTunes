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
    public async Task<IActionResult> Index(int artistPage = 1, string? genre = null)
    {
        if (User.Identity?.IsAuthenticated != true)
            return await GuestDiscovery.Show(this, db, "Browse", artistPage, genre: genre, browse: true);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();
        return View(await catalogue.GetAsync(userId, artistPage));
    }
}

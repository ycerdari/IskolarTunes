using System.Security.Claims;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("catalogues")]
public sealed class CataloguesController(CatalogueService catalogue) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int artistPage = 1)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();
        return View(await catalogue.GetAsync(userId, artistPage));
    }
}

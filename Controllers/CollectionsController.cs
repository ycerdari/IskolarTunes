using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("collections")]
public sealed class CollectionsController : Controller
{
    private readonly CollectionService _collections;
    private readonly UserManager<ApplicationUser> _userManager;

    public CollectionsController(CollectionService collections, UserManager<ApplicationUser> userManager)
    {
        _collections = collections;
        _userManager = userManager;
    }

    [HttpGet("{kind}/{id?}")]
    public async Task<IActionResult> Index(
        string kind,
        int? id,
        string? college,
        string? genre,
        string? type,
        string? user)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();

        var collection = await _collections.GetAsync(kind, id, college, genre, type, userId, user);
        return collection is null ? NotFound() : View(collection);
    }
}

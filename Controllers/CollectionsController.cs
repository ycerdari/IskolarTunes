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

    [HttpGet("release/{id:int:min(1)}")]
    public Task<IActionResult> Release(int id, int page = 1, bool queue = false) =>
        Index("release", id, null, null, null, null, page, queue);

    [HttpGet("{kind}/{id?}")]
    public async Task<IActionResult> Index(
        string kind,
        int? id,
        string? college,
        string? genre,
        string? type,
        string? user, int page = 1, bool queue = false)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();

        var collection = await _collections.GetAsync(kind, id, college, genre, type, userId, user, page);
        if (collection == null) return NotFound();
        if (queue) return Json(new { ok = true, message = "", data = new
        {
            collection.HasMore,
            tracks = collection.Tracks.Select(t => new { t.Id, t.Title, artist = t.ArtistName, t.Genre, t.College,
                duration = t.DurationSeconds, liked = t.LikedByMe, t.HasCover })
        } });
        return View(collection.Kind == "release" ? "Release" : "Index", collection);
    }
}

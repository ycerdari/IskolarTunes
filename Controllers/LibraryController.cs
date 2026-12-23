using IskolarTunes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace IskolarTunes.Controllers;

[Authorize, MusicNavigation]
[Route("library")]
public sealed class LibraryController : Controller
{
    private readonly LibraryService _library;
    private readonly UserManager<ApplicationUser> _userManager;

    public LibraryController(LibraryService library, UserManager<ApplicationUser> userManager)
    {
        _library = library;
        _userManager = userManager;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? filter, string? sort, string? view, string? q, int page = 1)
    {
        if (page is < 1 or > 1000000) return BadRequest();
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();

        var model = await _library.GetItemsAsync(userId, filter, sort, view, q, page);
        return View(model);
    }

    [HttpPost("createplaylist")]
    public async Task<IActionResult> CreatePlaylist(string? name)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();

        var result = await _library.CreatePlaylistAsync(userId, name);
        if (result.Success && result.PlaylistId is int id)
        {
            TempData["Success"] = result.Message;
            return RedirectToAction(nameof(PlaylistsController.Details), "Playlists", new { id });
        }
        TempData["LibraryError"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("createfolder")]
    public async Task<IActionResult> CreateFolder(string? name)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();

        var result = await _library.CreateFolderAsync(userId, name);
        if (result.Success)
            TempData["Success"] = result.Message;
        else
            TempData["LibraryError"] = result.Message;

        return RedirectToAction(nameof(Index));
    }

    [HttpGet("folders/{id:int}")]
    public async Task<IActionResult> Folder(int id, int page = 1, int choices = 1, string? find = null)
    {
        if (page is < 1 or > 1000000 || choices is < 1 or > 1000000 || find?.Length > 100) return BadRequest();
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var folder = await _library.GetFolderAsync(userId, id, page, choices, find);
        return folder is null ? NotFound() : View("Folder", folder);
    }

    [HttpPost("folders/{id:int}/items")]
    public async Task<IActionResult> AddFolderItem(int id, string? itemKey, string? find = null, int choices = 1)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();
        if (choices is < 1 or > 1000000 || find?.Length > 100) return BadRequest();
        var result = await _library.AddFolderItemAsync(userId, id, itemKey);
        SetResultMessage(result);
        return RedirectToAction(nameof(Folder), new { id, find, choices });
    }

    [HttpPost("folders/{folderId:int}/items/{itemId:int}/remove")]
    public async Task<IActionResult> RemoveFolderItem(int folderId, int itemId)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var result = await _library.RemoveFolderItemAsync(userId, folderId, itemId);
        SetResultMessage(result);
        return RedirectToAction(nameof(Folder), new { id = folderId });
    }

    [HttpPost("deletefolder/{id:int}")]
    public async Task<IActionResult> DeleteFolder(int id)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var result = await _library.DeleteFolderAsync(userId, id);
        SetResultMessage(result);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("release/{id:int}/save")]
    public async Task<IActionResult> SaveRelease(int id, bool save)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var result = await _library.SaveReleaseAsync(userId, id, save);
        SetResultMessage(result);
        return RedirectToAction("Index", "Collections", new { kind = "release", id });
    }

    [HttpPost("artist/{id:int}/save")]
    public async Task<IActionResult> SaveArtist(int id, bool save)
    {
        var userId = _userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var result = await _library.SaveArtistAsync(userId, id, save);
        SetResultMessage(result);
        return RedirectToAction("Index", new { filter = "artists" });
    }

    private void SetResultMessage(LibraryCreateResult result)
    {
        if (result.Success)
            TempData["Success"] = result.Message;
        else
            TempData["LibraryError"] = result.Message;
    }
}

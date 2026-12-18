using System.Security.Claims;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("dedications")]
public class DedicationsController : Controller
{
    private readonly DedicationService _dedications;
    private readonly UserSettingsService _settings;

    public DedicationsController(DedicationService dedications, UserSettingsService settings)
    {
        _dedications = dedications;
        _settings = settings;
    }

    [HttpGet("")]
    public Task<IActionResult> Index(string filter = "public", int page = 1) =>
        Board(filter, null, "recent", page, false);

    [HttpGet("wall")]
    public Task<IActionResult> Wall(string filter = "public", string? search = null, string sort = "recent", int page = 1) =>
        Board(filter, search, sort, page, true);

    private async Task<IActionResult> Board(string filter, string? search, string sort, int page, bool partial)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not string viewer) return Challenge();
        page = Math.Clamp(page, 1, 1000000);
        if (filter is not ("mine" or "for-you" or "archived")) filter = "public";
        var notes = await _dedications.GetWallAsync(viewer, filter, search, sort, 43, (page - 1) * 42);
        ViewData["More"] = notes.Count > 42;
        ViewData["BoardPage"] = page;
        ViewData["Filter"] = filter;
        ViewData["Code"] = (await _dedications.CodeAsync(viewer)).ToString("N");
        ViewData["Controls"] = await _dedications.ControlsAsync(viewer);
        var model = notes.Take(42).ToList();
        return partial ? PartialView("_Wall", model) : View("Index", model);
    }

    [HttpPost("control"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Control(int id, string mode, string? key)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not string viewer) return Challenge();
        if (!await _dedications.SetControlAsync(viewer, id, mode, key))
            return NotFound(new { ok = false, message = "This action is unavailable." });
        return Ok(new { ok = true, message = "Dedication preferences updated." });
    }

    [HttpGet("songs")]
    public async Task<IActionResult> Songs(string? search = null, int page = 1)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not string viewer) return Challenge();
        var tracks = await _dedications.GetComposeOptionsAsync(await _settings.AllowsExplicitAsync(viewer), search, page);
        return Json(new { tracks = tracks.Take(30), more = tracks.Count > 30 });
    }

    [HttpGet("compose")]
    public async Task<IActionResult> Compose()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var prefs = await _settings.GetAllAsync(userId);

        var vm = new DedicationComposeViewModel
        {
            Tracks = (await _dedications.GetComposeOptionsAsync(await _settings.AllowsExplicitAsync(userId))).ToList(),
            AnonymousByDefault = prefs["anon"] == "1"
        };
        return PartialView("_Composer", vm);
    }

    [HttpGet("details/{id:int}")]
    public async Task<IActionResult> Details(int id, string? key = null)
    {
        var vm = await _dedications.GetDetailsAsync(id, User.FindFirstValue(ClaimTypes.NameIdentifier), key);
        if (vm == null) return NotFound();
        return PartialView("_Reader", vm);
    }

    [HttpGet("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var vm = await _dedications.GetEditComposeAsync(id, userId);
        return vm == null ? NotFound() : PartialView("_Composer", vm);
    }

    [HttpGet("duplicate/{id:int}")]
    public async Task<IActionResult> Duplicate(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var vm = await _dedications.GetEditComposeAsync(id, userId);
        if (vm == null) return NotFound();
        vm.EditingId = null; // Duplicate is a draft until explicitly posted.
        return PartialView("_Composer", vm);
    }

    [HttpPost("update/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, string? toName, int trackId, string? message,
        string? fromName, bool sendAnonymously, string? paperTemplate, string? paperColor,
        string? handwriting, string? sticker, string? privacy)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var result = await _dedications.UpdateAsync(id, userId, toName, trackId, message,
            fromName, sendAnonymously, paperTemplate, paperColor, handwriting, sticker, privacy);
        return StatusCode(result.StatusCode, new { ok = result.Ok, message = result.Message });
    }

    [HttpPost("archive/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(int id, bool archived = true)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var result = await _dedications.SetArchiveAsync(id, userId, archived);
        return StatusCode(result.StatusCode, new { ok = result.Ok, message = result.Message });
    }

    [HttpPost("delete/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var result = await _dedications.DeleteOwnAsync(id, userId);
        return StatusCode(result.StatusCode, new { ok = result.Ok, message = result.Message });
    }

    [HttpPost("create"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? toName, int trackId, string? message, string? fromName, bool sendAnonymously, string? paperTemplate, string? paperColor,
        string? handwriting, string? sticker, string? privacy, string? recipientCode = null)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();

        var result = await _dedications.CreateAsync(userId, toName, trackId, message, null, sendAnonymously, paperTemplate, paperColor, handwriting, sticker, privacy, recipientCode);
        return StatusCode(result.StatusCode, new
        {
            ok = result.Ok,
            message = result.Message,
            data = result.Id.HasValue ? new { id = result.Id.Value } : null
        });
    }

    [HttpPost("report"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Report(int id, string? reason, string? key = null)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();

        var result = await _dedications.ReportAsync(id, userId, reason, key);
        return StatusCode(result.StatusCode, new
        {
            ok = result.Ok,
            message = result.Message,
            data = (object?)null
        });
    }
}

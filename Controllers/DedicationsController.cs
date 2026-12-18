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
    public IActionResult Index() => View();

    [HttpGet("wall")]
    public async Task<IActionResult> Wall(string filter = "for-you", string? search = null, string sort = "recent")
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var notes = await _dedications.GetWallAsync(userId, filter, search, sort);
        return PartialView("_Wall", notes);
    }

    [HttpGet("compose")]
    public async Task<IActionResult> Compose()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var prefs = await _settings.GetAllAsync(userId);

        var vm = new DedicationComposeViewModel
        {
            Tracks = (await _dedications.GetComposeOptionsAsync()).ToList(),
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
        string? handwriting, string? sticker, string? privacy)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();

        var result = await _dedications.CreateAsync(userId, toName, trackId, message, fromName, sendAnonymously, paperTemplate, paperColor, handwriting, sticker, privacy);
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

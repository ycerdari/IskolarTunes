using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IskolarTunes.Controllers;

[Authorize, MusicNavigation, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MixesController(ApplicationDbContext db, SmartMixService mixes, UserSettingsService settings) : Controller
{
    private string Listener => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private IQueryable<SmartMix> Mine => db.SmartMixes.Where(m => m.OwnerId == Listener);

    [HttpGet]
    public async Task<IActionResult> Index(int id, CancellationToken ct)
    {
        var rule = id == 0 ? new SmartMix() : await Mine.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, ct);
        return rule == null ? NotFound() : await Show(rule, ct);
    }

    [HttpGet]
    public IActionResult Preview() => RedirectToAction(nameof(Index));

    [HttpPost]
    public async Task<IActionResult> Preview([Bind(Prefix = "Rule")] SmartMix rule, CancellationToken ct)
    {
        if (rule.Id != 0 && !await Mine.AnyAsync(m => m.Id == rule.Id, ct)) return NotFound();
        return await Show(rule, ct);
    }

    private async Task<IActionResult> Show(SmartMix rule, CancellationToken ct)
    {
        if (rule.From > rule.Until || rule.From == DateOnly.MinValue || rule.Until == DateOnly.MaxValue)
            ModelState.AddModelError("", "Choose a valid upload date range.");
        var neutral = (await settings.GetAllAsync(Listener))["priv"] == "1";
        return View("Index", new SmartMixViewModel(rule,
            await Mine.AsNoTracking().OrderBy(m => m.Name).Take(60).ToListAsync(ct),
            ModelState.IsValid ? await mixes.Preview(Listener, rule, neutral, ct) : [], neutral));
    }

    [HttpPost]
    public async Task<IActionResult> Save([Bind(Prefix = "Rule")] SmartMix rule, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rule.Name)) ModelState.AddModelError("", "Name this mix before saving.");
        if (rule.Id == 0 && await Mine.CountAsync(ct) >= 60) ModelState.AddModelError("", "Remove a saved mix first. You can keep up to 60.");
        if (!ModelState.IsValid || rule.From > rule.Until || rule.From == DateOnly.MinValue || rule.Until == DateOnly.MaxValue)
            return await Show(rule, ct);
        var row = rule.Id == 0 ? new SmartMix { OwnerId = Listener } : await Mine.SingleOrDefaultAsync(m => m.Id == rule.Id, ct);
        if (row == null) return NotFound();
        if (row.Revision != rule.Revision) return Conflict("This mix changed. Reopen the saved mix.");
        if (row.Id == 0) db.SmartMixes.Add(row);
        row.Name = rule.Name!.Trim();
        row.Artist = rule.Artist;
        row.College = rule.College;
        row.Genre = rule.Genre;
        row.From = rule.From;
        row.Until = rule.Until;
        row.Unplayed = rule.Unplayed;
        row.Revision = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict("This mix changed. Reopen the saved mix."); }
        return RedirectToAction(nameof(Index), new { row.Id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, Guid revision, CancellationToken ct)
    {
        if (await Mine.Where(m => m.Id == id && m.Revision == revision).ExecuteDeleteAsync(ct) == 0) return NotFound();
        return RedirectToAction(nameof(Index));
    }
}

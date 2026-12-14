using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize, MusicNavigation]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("dedication-capsule")]
public sealed class DedicationCapsuleController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    private string? OwnerId => User.FindFirstValue(ClaimTypes.NameIdentifier);
    private static DateOnly Today => CapsuleRules.ManilaDay(DateTimeOffset.UtcNow);

    private IQueryable<DedicationCapsule> Mine(string ownerId) =>
        db.DedicationCapsules.Where(c => c.OwnerId == ownerId);

    private IQueryable<Track> EligibleTracks(bool allowExplicit) => db.Tracks.AsNoTracking().PublicTracks(allowExplicit)
        .Where(t => !db.UserSettings.Any(s => s.UserId == t.UploaderId && s.Key == "allowded" && s.Value == "0"));

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        if (OwnerId is not { } ownerId) return Challenge();
        var today = Today;
        // Do not select the sealed message or song into the list, even for its owner.
        var capsules = await Mine(ownerId).AsNoTracking().OrderBy(c => c.UnlockOnManila)
            .ThenByDescending(c => c.Id)
            .Select(c => new CapsuleSummary(c.Id, c.Label, c.UnlockOnManila, c.UnlockOnManila <= today))
            .ToListAsync();
        return View(new CapsuleListViewModel(today, capsules));
    }

    [HttpGet("compose")]
    public async Task<IActionResult> Compose(string? q)
    {
        if (OwnerId is not { } ownerId) return Challenge();
        var allowExplicit = await settings.AllowsExplicitAsync(ownerId);
        return View(await ComposePage(new CapsuleComposeViewModel { UnlockOnManila = Today.AddDays(1) }, q, allowExplicit));
    }

    [HttpPost("compose"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Compose([Bind(Prefix = "Input")] CapsuleComposeViewModel input, string? q)
    {
        if (OwnerId is not { } ownerId) return Challenge();
        var today = Today;
        var label = input.Label?.Trim() ?? string.Empty;
        var message = input.Message?.Trim() ?? string.Empty;
        if (label.Length == 0 || label.Length > 80) ModelState.AddModelError("Input." + nameof(input.Label), "Enter a label of 1–80 characters.");
        if (message.Length == 0 || message.Length > 500) ModelState.AddModelError("Input." + nameof(input.Message), "Enter a letter of 1–500 characters.");
        if (input.UnlockOnManila is not { } date || !CapsuleRules.CanSeal(date, today))
            ModelState.AddModelError("Input." + nameof(input.UnlockOnManila), "Choose a future Manila date within ten years.");
        var allowExplicit = await settings.AllowsExplicitAsync(ownerId);
        if (!await EligibleTracks(allowExplicit).AnyAsync(t => t.Id == input.TrackId))
            ModelState.AddModelError("Input." + nameof(input.TrackId), "Choose an available song that accepts dedications.");
        if (!ModelState.IsValid) return View(await ComposePage(input, q, allowExplicit));

        // Serialize the count and insert for this owner to limit stored capsules.
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (await Mine(ownerId).CountAsync() >= 50)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(string.Empty, "You can store up to 50 capsules. Delete one before creating another.");
            return View(await ComposePage(input, q, allowExplicit));
        }
        db.DedicationCapsules.Add(new DedicationCapsule
        {
            OwnerId = ownerId, Label = label, Message = message, TrackId = input.TrackId,
            UnlockOnManila = input.UnlockOnManila!.Value, CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("open/{id:int}")]
    public async Task<IActionResult> Open(int id)
    {
        if (OwnerId is not { } ownerId) return Challenge();
        var today = Today;
        // Both owner and date are checked in SQL before retrieving the private letter.
        var capsule = await Mine(ownerId).AsNoTracking().Where(c => c.Id == id && c.UnlockOnManila <= today)
            .Select(c => new { c.Label, c.UnlockOnManila, c.Message, c.TrackId }).SingleOrDefaultAsync();
        if (capsule is null) return NotFound();
        var allowExplicit = await settings.AllowsExplicitAsync(ownerId);
        var track = await EligibleTracks(allowExplicit).Where(t => t.Id == capsule.TrackId)
            .Select(t => new CapsulePlayableTrack(t.Id, t.Title, t.Uploader!.ArtistProfile!.StageName,
                t.College, t.DurationSeconds, t.Genre, t.CoverImagePath != null && t.CoverImagePath != ""))
            .SingleOrDefaultAsync();
        return View(new CapsuleOpenViewModel(capsule.Label, capsule.UnlockOnManila, capsule.Message, track));
    }

    [HttpGet("delete/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (OwnerId is not { } ownerId) return Challenge();
        var today = Today;
        var summary = await Mine(ownerId).AsNoTracking().Where(c => c.Id == id)
            .Select(c => new CapsuleSummary(c.Id, c.Label, c.UnlockOnManila, c.UnlockOnManila <= today))
            .SingleOrDefaultAsync();
        return summary is null ? NotFound() : View(summary);
    }

    [HttpPost("delete/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        if (OwnerId is not { } ownerId) return Challenge();
        var removed = await Mine(ownerId).Where(c => c.Id == id).ExecuteDeleteAsync();
        return removed == 0 ? NotFound() : RedirectToAction(nameof(Index));
    }

    private async Task<CapsuleComposePage> ComposePage(CapsuleComposeViewModel input, string? q, bool allowExplicit)
    {
        q = (q ?? string.Empty).Trim();
        if (q.Length > 100) q = q[..100];
        var eligible = EligibleTracks(allowExplicit);
        var filtered = eligible.Where(t => q == "" || t.Title.Contains(q) || t.Uploader!.ArtistProfile!.StageName.Contains(q));
        var tracks = await filtered.OrderBy(t => t.Title).ThenBy(t => t.Id).Take(100)
            .Select(t => new CapsuleTrackOption(t.Id, t.Title, t.Uploader!.ArtistProfile!.StageName)).ToListAsync();
        if (input.TrackId > 0 && tracks.All(t => t.Id != input.TrackId))
        {
            var selected = await eligible.Where(t => t.Id == input.TrackId)
                .Select(t => new CapsuleTrackOption(t.Id, t.Title, t.Uploader!.ArtistProfile!.StageName)).SingleOrDefaultAsync();
            if (selected is not null) tracks.Insert(0, selected);
        }
        return new CapsuleComposePage(input, Today, tracks, q);
    }
}

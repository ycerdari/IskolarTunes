using System.Security.Claims;
using IskolarTunes.Data;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize]
[Route("unheard")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UnheardController(ApplicationDbContext db, UserSettingsService settings) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? genre, string? college, int? trackId, bool reveal = false,
        CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        genre = string.IsNullOrWhiteSpace(genre) ? null : genre.Trim();
        if (genre?.Length > 100) genre = null;
        if (college != null && !Colleges.Choices.Contains(college)) college = null;
        var allowExplicit = await settings.AllowsExplicitAsync(userId, cancellationToken);
        var all = db.Tracks.AsNoTracking().PublicTracks(allowExplicit).Where(t => t.UploaderId != userId);
        var primaryGenres = await all.Where(t => t.Genre != null && t.Genre != "")
            .Select(t => t.Genre!).Distinct().ToListAsync(cancellationToken);
        var linkedGenres = await all.SelectMany(t => t.TrackGenres.Select(g => g.CustomName ?? g.Genre.Name))
            .Distinct().ToListAsync(cancellationToken);
        var genres = primaryGenres.Concat(linkedGenres).Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g => g, StringComparer.OrdinalIgnoreCase).ToArray();
        var filtered = all;
        if (genre != null) filtered = filtered.Where(t => t.Genre == genre || t.TrackGenres.Any(g => g.Genre.Name == genre || g.CustomName == genre));
        if (college != null) filtered = filtered.Where(t => t.College == college);
        var ids = (await FairRotation.PickAsync(filtered, DateTime.UtcNow, cancellationToken)).ToArray();
        var position = trackId.HasValue ? Array.IndexOf(ids, trackId.Value) : 0;
        // A song may change rotation rank during a visit. Reveal the exact requested public song,
        // not a replacement at the same position. Non-public and non-matching IDs are rejected.
        var selectedId = trackId ?? ids.FirstOrDefault();
        HomeTrackViewModel? details = null;
        if (selectedId != 0)
        {
            details = await filtered.Where(t => t.Id == selectedId).Select(t => new HomeTrackViewModel
            {
                Id = t.Id, Title = t.Title, ArtistId = t.UploaderId,
                ArtistName = t.Uploader!.ArtistProfile!.StageName, College = t.College,
                Genre = t.Genre, DurationSeconds = t.DurationSeconds, HasCover = t.CoverImagePath != null,
                LikedByMe = reveal && t.Likes.Any(l => l.UserId == userId), LikeCount = reveal ? t.Likes.Count() : 0
            }).FirstOrDefaultAsync(cancellationToken);
            if (details == null) return trackId.HasValue ? NotFound() : RedirectToAction(nameof(Index), new { genre, college });
        }
        else if (trackId.HasValue) return NotFound();
        int? next = null;
        if (ids.Length > 0)
        {
            var nextId = ids[(position + 1) % ids.Length];
            if (nextId != selectedId) next = nextId;
        }
        return View(new UnheardViewModel
        {
            TrackId = details?.Id, NextTrackId = next, Position = position >= 0 && details != null ? position + 1 : 0,
            Count = ids.Length, Genre = genre, College = college, Genres = genres,
            Revealed = reveal ? details : null
        });
    }
}

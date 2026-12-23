using System.Security.Claims;
using System.Text.Json;
using IskolarTunes.Data;
using IskolarTunes.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Controllers;

[Authorize, Route("secret-sessions/shelf")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SecretSessionsController(ApplicationDbContext db, IConfiguration config) : Controller
{
    private bool Enabled => config.GetValue("SecretSessions:Enabled", true);

    [HttpGet]
    public async Task<IActionResult> Read(CancellationToken ct)
    {
        if (!Enabled) return NotFound();
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not string owner) return Challenge();
        var row = await db.SecretShelves.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == owner, ct);
        if (row is null) return Json(new { revision = Guid.Empty, records = Array.Empty<object>() });
        return Json(new { row.Revision, records = JsonSerializer.Deserialize<JsonElement>(row.Document) });
    }

    public sealed record SaveRequest(Guid Revision, JsonElement Records);

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(5_000_000)]
    public async Task<IActionResult> Save([FromBody] SaveRequest? request, CancellationToken ct)
    {
        if (!Enabled) return NotFound();
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not string owner) return Challenge();
        if (!ModelState.IsValid || request is null || request.Records.ValueKind != JsonValueKind.Array ||
            request.Records.GetArrayLength() > 24) return BadRequest();

        var ids = new HashSet<Guid>();
        foreach (var record in request.Records.EnumerateArray())
        {
            if (record.ValueKind != JsonValueKind.Object ||
                !record.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
                !id.TryGetGuid(out var key) || !ids.Add(key) ||
                !record.TryGetProperty("v", out var version) || version.ValueKind != JsonValueKind.Number ||
                !version.TryGetInt32(out var v) || v != 1 ||
                !record.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(title.GetString()) || title.GetString()!.Length > 48)
                return BadRequest();
        }

        var document = request.Records.GetRawText();
        if (document.Length > 4_000_000) return BadRequest();
        var row = await db.SecretShelves.SingleOrDefaultAsync(x => x.UserId == owner, ct);
        if ((row?.Revision ?? Guid.Empty) != request.Revision) return Conflict();
        if (row is null)
        {
            row = new SecretShelf { UserId = owner, Document = document };
            db.SecretShelves.Add(row);
        }
        row.Document = document;
        row.Revision = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (DbUpdateException) when (request.Revision == Guid.Empty)
        {
            // A second tab may have inserted the initial shelf during this request.
            if (await db.SecretShelves.AsNoTracking().AnyAsync(x => x.UserId == owner, ct)) return Conflict();
            throw;
        }
        return Json(new { row.Revision });
    }
}

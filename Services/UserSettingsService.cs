using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public class UserSettingsService
{
    private readonly ApplicationDbContext _db;
    // This service is scoped to a request. Never share preferences across listeners.
    private readonly Dictionary<string, Dictionary<string, string>> _loaded = new(StringComparer.Ordinal);

    public UserSettingsService(ApplicationDbContext db) => _db = db;

    // Every catalog key, using the saved value when valid, otherwise the default.
    public async Task<Dictionary<string, string>> GetAllAsync(string userId)
    {
        if (_loaded.TryGetValue(userId, out var cached)) return new(cached);
        var saved = await _db.UserSettings.AsNoTracking()
            .Where(s => s.UserId == userId)
            .Select(s => new { s.Key, s.Value }).ToDictionaryAsync(s => s.Key, s => s.Value);

        _loaded[userId] = SettingsCatalog.All.ToDictionary(
            d => d.Key,
            d => saved.TryGetValue(d.Key, out var v) && SettingsCatalog.IsValid(d, v) ? v : d.Default);
        return new(_loaded[userId]);
    }

    // Returns false for an unknown key, a Coming soon setting, or an out-of-range value.
    public async Task<bool> SetAsync(string userId, string key, string value)
    {
        var def = SettingsCatalog.Find(key);
        if (def == null || def.Status != SettingStatus.Live || !SettingsCatalog.IsValid(def, value))
            return false;

        var row = await _db.UserSettings.FirstOrDefaultAsync(s => s.UserId == userId && s.Key == key);
        if (row == null)
            _db.UserSettings.Add(new UserSetting { UserId = userId, Key = key, Value = value });
        else
            row.Value = value;

        await _db.SaveChangesAsync();
        _loaded.Remove(userId);
        return true;
    }

    // A missing row means the default (allowed).
    public async Task<bool> AllowsExplicitAsync(string? userId, CancellationToken ct = default) =>
        string.IsNullOrEmpty(userId)
        || (_loaded.TryGetValue(userId, out var cached) ? cached["expl"] != "0"
        : !await _db.UserSettings.AsNoTracking()
            .AnyAsync(s => s.UserId == userId && s.Key == "expl" && s.Value == "0", ct));

    public async Task ResetAsync(string userId)
    {
        await _db.UserSettings.Where(s => s.UserId == userId).ExecuteDeleteAsync();
        _loaded.Remove(userId);
    }
}
using System.Security.Cryptography;
using System.Text;
using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public static class PlaylistSharing
{
    public static string Code() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    public static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant())));

    public static IQueryable<Playlist> EditableBy(this ApplicationDbContext db, string user) =>
        db.Playlists.Where(p => p.OwnerId == user || db.PlaylistGuests.Any(g =>
            g.PlaylistId == p.Id && g.UserId == user && g.CanEdit));

    public static Task<bool> Invited(ApplicationDbContext db, int id, string? user) =>
        db.PlaylistGuests.AnyAsync(g => user != null && g.PlaylistId == id && g.UserId == user);
}

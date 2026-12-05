using IskolarTunes.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record FollowResult(bool Ok, bool Following, string? Error = null, bool Missing = false);

public sealed class FollowService(ApplicationDbContext db, NotificationService notifications)
{
    public IQueryable<Follow> Following(string userId) =>
        db.Follows.AsNoTracking().Where(follow => follow.UserId == userId);

    public async Task<bool> AllowsFollowsAsync(string artistId) =>
        !await db.UserSettings.AnyAsync(setting => setting.UserId == artistId
            && setting.Key == "allowfollows" && setting.Value == "0");

    public async Task<FollowResult> SetAsync(string userId, int artistProfileId, bool following)
    {
        var artistId = await db.ArtistProfiles.AsNoTracking()
            .Where(profile => profile.Id == artistProfileId && profile.Status == ArtistStatus.Approved)
            .Select(profile => profile.UserId).SingleOrDefaultAsync();
        if (artistId == null || !await db.Users.AnyAsync(user => user.Id == userId))
            return new(false, false, "Account unavailable.", Missing: true);
        if (artistId == userId) return new(false, false, "You cannot follow yourself.");
        if (!await AllowsFollowsAsync(artistId)) return new(false, false, "This artist has turned off follows.");

        var existing = await db.Follows.SingleOrDefaultAsync(follow =>
            follow.UserId == userId && follow.ArtistProfileId == artistProfileId);
        if ((existing != null) == following) return new(true, following);

        if (!following)
        {
            db.Follows.Remove(existing!);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) when (existing != null)
            {
                db.Entry(existing).State = EntityState.Detached;
            }
            return new(true, false);
        }

        var follow = new Follow { UserId = userId, ArtistProfileId = artistProfileId };
        db.Follows.Add(follow);
        var notification = await notifications.AddFollowAsync(userId, artistId);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.Entry(follow).State = EntityState.Detached;
            if (notification != null) db.Entry(notification).State = EntityState.Detached;
        }
        return new(true, true);
    }
}

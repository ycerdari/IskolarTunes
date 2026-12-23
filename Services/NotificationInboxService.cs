using System.Globalization;
using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record InboxTarget(NotificationTargetType Kind, string Id, string? ArtistUserId = null,
    string? Title = null, string? Artist = null, string? College = null, int Duration = 0,
    string? Genre = null, bool HasCover = false, bool Liked = false, int Likes = 0, int? ReleaseId = null);

public enum InboxScope { Listener, Studio }

public sealed class NotificationInboxService(ApplicationDbContext db, FollowService follows)
{
    private IQueryable<Notification> Inbox(string userId, InboxScope scope)
    {
        // Older review notices predate ArtistReview. Other system messages stay in the listener inbox.
        var studio = scope == InboxScope.Studio;
        return db.Notifications.Where(n => n.UserId == userId && !n.IsDeleted &&
            (n.Type == NotificationType.Follow || n.Type == NotificationType.ArtistReview ||
                n.Type == NotificationType.TrackModeration ||
                (n.Type == NotificationType.System && n.ActorName == "IskolarTunes" &&
                    n.Text.StartsWith("Your artist request was "))) == studio);
    }

    public Task<int> UnreadCountAsync(string userId, InboxScope scope = InboxScope.Listener) => Inbox(userId, scope).CountAsync(n => !n.IsRead);

    public async Task<NotificationPanelViewModel> PageAsync(string userId, string? tab, int page, InboxScope scope = InboxScope.Listener)
    {
        const int pageSize = 30;
        tab = string.Equals(tab, "unread", StringComparison.OrdinalIgnoreCase) ? "unread" : "all";
        var unread = await UnreadCountAsync(userId, scope);
        var query = Inbox(userId, scope).AsNoTracking();
        if (tab == "unread") query = query.Where(n => !n.IsRead);
        var count = tab == "unread" ? unread : await query.CountAsync();
        var lastPage = count == 0 ? 1 : 1 + (count - 1) / pageSize;
        page = Math.Clamp(page, 1, lastPage);

        var items = await query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(n => new NotificationItemViewModel(n.Id, n.Type, n.ActorName, n.Text, n.IsRead,
                n.CreatedAt, n.Type == NotificationType.Follow && n.TargetType == NotificationTargetType.Artist
                    && n.TargetId != userId && db.ArtistProfiles.Any(p => p.UserId == n.TargetId
                        && p.Status == ArtistStatus.Approved
                        && !db.UserSettings.Any(s => s.UserId == p.UserId && s.Key == "allowfollows" && s.Value == "0")
                        && !db.Follows.Any(f => f.UserId == userId && f.ArtistProfileId == p.Id))))
            .ToListAsync();
        return new NotificationPanelViewModel(tab, page, page < lastPage, unread, items);
    }

    public async Task<Notification?> MarkAsync(string userId, int id, bool read, InboxScope scope = InboxScope.Listener)
    {
        var notification = await Inbox(userId, scope).SingleOrDefaultAsync(n => n.Id == id);
        if (notification == null) return null;
        notification.IsRead = read;
        await db.SaveChangesAsync();
        return notification;
    }

    public Task<int> MarkAllAsync(string userId, InboxScope scope = InboxScope.Listener) =>
        Inbox(userId, scope).Where(n => !n.IsRead).ExecuteUpdateAsync(set => set.SetProperty(n => n.IsRead, true));

    public Task<int> RemoveAsync(string userId, int id, InboxScope scope = InboxScope.Listener) =>
        Inbox(userId, scope).Where(n => n.Id == id).ExecuteUpdateAsync(set => set.SetProperty(n => n.IsDeleted, true));

    public async Task<FollowResult> FollowBackAsync(string userId, int id, InboxScope scope = InboxScope.Listener)
    {
        // Following is idempotent. Mark the notice only after the follow succeeds.
        var note = await Inbox(userId, scope).SingleOrDefaultAsync(n => n.Id == id && n.Type == NotificationType.Follow
            && n.TargetType == NotificationTargetType.Artist);
        if (note == null) return new(false, false, "Notification unavailable.", Missing: true);
        var profileId = await db.ArtistProfiles.Where(p => p.UserId == note.TargetId && p.Status == ArtistStatus.Approved)
            .Select(p => (int?)p.Id).SingleOrDefaultAsync();
        if (profileId == null) return new(false, false, "Artist unavailable.", Missing: true);
        var result = await follows.SetAsync(userId, profileId.Value, true);
        if (!result.Ok) return result;
        note.IsRead = true;
        await db.SaveChangesAsync();
        return result;
    }

    public async Task<InboxTarget?> GetTargetAsync(Notification notification)
    {
        var id = notification.TargetId;
        if (string.IsNullOrEmpty(id)) return null;
        if (notification.TargetType == NotificationTargetType.Artist)
        {
            return await db.ArtistProfiles.AnyAsync(p => p.UserId == id && p.Status == ArtistStatus.Approved)
                ? new InboxTarget(NotificationTargetType.Artist, id, id) : null;
        }
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
        if (notification.TargetType == NotificationTargetType.Dedication)
        {
            // The reader endpoint rechecks the dedication's visibility and artist preferences.
            return new InboxTarget(NotificationTargetType.Dedication, id);
        }
        if (notification.TargetType != NotificationTargetType.Track) return null;
        var allowExplicit = !await db.UserSettings.AnyAsync(s =>
            s.UserId == notification.UserId && s.Key == "expl" && s.Value == "0");
        return await db.Tracks.AsNoTracking().PublicTracks(allowExplicit)
            .Where(t => t.Id == number && (t.ReleaseId == null ||
                (t.Release != null && t.Release.AdminDeletedAt == null && t.Release.OwnerId == t.UploaderId)))
            .Select(t => new InboxTarget(NotificationTargetType.Track, id, t.UploaderId, t.Title,
                t.Uploader!.ArtistProfile!.StageName, t.College, t.DurationSeconds, t.Genre, t.CoverImagePath != null,
                t.Likes.Any(like => like.UserId == notification.UserId), t.Likes.Count,
                t.ReleaseId))
            .SingleOrDefaultAsync();
    }
}

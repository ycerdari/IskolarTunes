using System.Globalization;
using IskolarTunes.Data;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

// Event producers save the staged rows and their source event in the same transaction.
public sealed class NotificationService(ApplicationDbContext db)
{
    public async Task AddFirstPublicationAsync(int trackId, CancellationToken cancellationToken = default)
    {
        var tracks = db.Tracks.AsNoTracking().PublicTracks().Where(track => track.Id == trackId);
        var now = DateTime.UtcNow;
        // The conditional database update grants a single publisher the right to notify, even
        // when nobody follows yet or the recipients later remove their notifications.
        var claimed = await tracks.Where(track => track.FirstPublishedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(track => track.FirstPublishedAt, now), cancellationToken);

        var tracked = db.ChangeTracker.Entries<Track>().FirstOrDefault(entry => entry.Entity.Id == trackId);
        if (tracked != null)
        {
            var publishedAt = claimed != 0 ? now : await tracks.Select(track => track.FirstPublishedAt)
                .SingleOrDefaultAsync(cancellationToken);
            if (publishedAt.HasValue)
            {
                var property = tracked.Property(track => track.FirstPublishedAt);
                property.OriginalValue = property.CurrentValue = publishedAt;
                property.IsModified = false;
            }
        }
        if (claimed == 0) return;

        var publication = await tracks.Select(track => new
        {
            track.UploaderId,
            track.Title,
            track.Uploader!.ArtistProfile!.StageName,
            track.IsExplicit
        }).SingleAsync(cancellationToken);
        var recipients = await FollowersWithAlerts(publication.UploaderId, "nrel").ToListAsync(cancellationToken);
        if (publication.IsExplicit)
        {
            // Followers who turned explicit content off would get a notification that opens nothing.
            var blocked = await db.UserSettings
                .Where(s => s.Key == "expl" && s.Value == "0" && recipients.Contains(s.UserId))
                .Select(s => s.UserId)
                .ToListAsync(cancellationToken);
            recipients = recipients.Except(blocked).ToList();
        }
        foreach (var recipient in recipients)
            Add(recipient, NotificationType.Release, publication.StageName, $"released “{publication.Title}”.",
                NotificationTargetType.Track, trackId.ToString(CultureInfo.InvariantCulture));
    }

    public async Task<bool> CanReceiveDedicationAsync(string toName, CancellationToken cancellationToken = default)
        => (await FindDedicationRecipientAsync(toName, cancellationToken))?.AllowsDedications != false;

    public async Task AddDedicationAsync(Dedication dedication, CancellationToken cancellationToken = default)
    {
        var recipient = await FindDedicationRecipientAsync(dedication.ToName, cancellationToken);
        if (recipient is not { AllowsDedications: true, WantsAlerts: true }) return;

        Add(recipient.UserId, NotificationType.Dedication, dedication.IsAnonymous ? "Anonymous" : dedication.FromName,
            "dedicated a song to you.", NotificationTargetType.Dedication,
            dedication.Id.ToString(CultureInfo.InvariantCulture));
    }

    public async Task<Notification?> AddFollowAsync(string followerId, string artistUserId, CancellationToken cancellationToken = default)
    {
        if (followerId == artistUserId || !await db.ArtistProfiles.AnyAsync(
                profile => profile.UserId == artistUserId && profile.Status == ArtistStatus.Approved, cancellationToken))
            return null;

        var actor = await db.Users.AsNoTracking().Where(user => user.Id == followerId).Select(user => new
        {
            StageName = user.ArtistProfile != null && user.ArtistProfile.Status == ArtistStatus.Approved
                ? user.ArtistProfile.StageName : null,
            DisplayName = !user.PublicFields.HasFlag(ProfileField.FullName) ||
                db.UserSettings.Any(setting => setting.UserId == user.Id && setting.Key == "vis" && setting.Value == "1")
                ? null : user.FullName
        }).SingleOrDefaultAsync(cancellationToken);
        if (actor == null) return null;

        var name = actor.StageName ?? actor.DisplayName;
        return Add(artistUserId, NotificationType.Follow, string.IsNullOrWhiteSpace(name) ? "A listener" : name,
            "started following you.", actor.StageName == null ? NotificationTargetType.None : NotificationTargetType.Artist,
            actor.StageName == null ? null : followerId);
    }

    public async Task AddArtistReviewAsync(string artistUserId, bool approved, string? note = null, CancellationToken cancellationToken = default)
    {
        if (!await db.Users.AnyAsync(user => user.Id == artistUserId, cancellationToken)) return;
        var message = approved ? "Your artist request was approved. You can now publish songs."
            : "Your artist request was rejected.";
        if (!approved && !string.IsNullOrWhiteSpace(note))
        {
            // Preserve all 300 characters of a long reason in the artist's private inbox.
            message = message.Length + 1 + note.Length <= 300 ? $"{message} {note}" : note;
        }
        Add(artistUserId, NotificationType.ArtistReview, "IskolarTunes", message);
    }

    public async Task AddArtistApplicationAsync(string stageName, CancellationToken cancellationToken = default)
    {
        var admins = await (from user in db.Users
                            join membership in db.UserRoles on user.Id equals membership.UserId
                            join role in db.Roles on membership.RoleId equals role.Id
                            where role.Name == RoleNames.Admin
                            select user.Id).ToListAsync(cancellationToken);
        foreach (var adminId in admins)
            Add(adminId, NotificationType.System, stageName, "submitted an artist request for review.");
    }

    public async Task AddGigAsync(string artistUserId, string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var artist = await db.ArtistProfiles.AsNoTracking()
            .Where(profile => profile.UserId == artistUserId && profile.Status == ArtistStatus.Approved)
            .Select(profile => profile.StageName).SingleOrDefaultAsync(cancellationToken);
        if (artist == null) return;

        var recipients = await FollowersWithAlerts(artistUserId, "ngig").ToListAsync(cancellationToken);
        foreach (var recipient in recipients)
            Add(recipient, NotificationType.Gig, artist, text, NotificationTargetType.Artist, artistUserId);
    }

    private IQueryable<string> FollowersWithAlerts(string artistUserId, string settingKey) =>
        db.Follows.Where(follow => follow.ArtistProfile.UserId == artistUserId &&
            !db.UserSettings.Any(setting => setting.UserId == follow.UserId && setting.Key == settingKey && setting.Value == "0"))
            .Select(follow => follow.UserId);

    private sealed record DedicationRecipient(string UserId, bool AllowsDedications, bool WantsAlerts);

    private async Task<DedicationRecipient?> FindDedicationRecipientAsync(string toName, CancellationToken cancellationToken)
    {
        var name = toName.Trim();
        if (name.Length == 0) return null;
        var matches = await db.Users.AsNoTracking().Where(user => user.FullName == name)
            .Select(user => new DedicationRecipient(user.Id,
                !db.UserSettings.Any(setting => setting.UserId == user.Id && setting.Key == "recv" && setting.Value == "0"),
                !db.UserSettings.Any(setting => setting.UserId == user.Id && setting.Key == "nded" && setting.Value == "0")))
            .Take(2).ToListAsync(cancellationToken);
        return matches.Count == 1 ? matches[0] : null;
    }

    private Notification Add(string recipient, NotificationType type, string actor, string text,
        NotificationTargetType target = NotificationTargetType.None, string? targetId = null)
    {
        var row = new Notification
        {
            UserId = recipient, Type = type, ActorName = actor[..Math.Min(actor.Length, 150)],
            Text = text[..Math.Min(text.Length, 300)], TargetType = target, TargetId = targetId
        };
        db.Notifications.Add(row);
        return row;
    }
}

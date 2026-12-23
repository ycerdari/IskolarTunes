using System.Data;
using System.Text.Json;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class AdminAccountTransferService
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    public AdminAccountTransferService(ApplicationDbContext db, UserManager<ApplicationUser> users)
    {
        _db = db;
        _users = users;
    }

    public async Task<string?> TransferAsync(AdminAccountTransferViewModel input, string initiatedByUserId, CancellationToken cancellationToken = default)
    {
        if (input.Confirmation != "TRANSFER" || string.IsNullOrWhiteSpace(input.AuditReason) || input.AuditReason.Length > 300)
            return "Enter a transfer reason and type TRANSFER to confirm.";
        if (input.SourceUserId == input.DestinationUserId) return "Choose two different accounts.";

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var source = await _db.Users.IgnoreQueryFilters()
            .Include(user => user.ArtistProfile)
            .SingleOrDefaultAsync(user => user.Id == input.SourceUserId, cancellationToken);
        var destination = await _db.Users.IgnoreQueryFilters()
            .Include(user => user.ArtistProfile)
            .SingleOrDefaultAsync(user => user.Id == input.DestinationUserId, cancellationToken);
        if (source == null || destination == null) return "The source or destination account could not be found.";
        if (source.AdminArchivedAt == null) return "Archive the source account before transferring its content.";
        if (await _db.AdminAccountTransfers.AnyAsync(t => t.SourceUserId == source.Id
            && t.CreatedAt >= source.AdminArchivedAt.Value, cancellationToken))
            return "This archived account has already been transferred.";
        if (destination.AdminArchivedAt != null || destination.AdminSuspendedAt != null)
            return "The destination account must be active.";

        var tracks = await _db.Tracks.IgnoreQueryFilters().Where(track => track.UploaderId == source.Id).ToListAsync(cancellationToken);
        var releases = await _db.Releases.IgnoreQueryFilters().Where(release => release.OwnerId == source.Id).ToListAsync(cancellationToken);
        var needsArtist = tracks.Count != 0 || releases.Count != 0;
        if (needsArtist && destination.ArtistProfile == null)
        {
            var stageName = input.NewArtistStageName?.Trim();
            if (string.IsNullOrWhiteSpace(stageName)) return "Enter a stage name for the destination Artist profile.";
            if (stageName.Length > 60) return "Stage names must be 60 characters or fewer.";
            if (await _db.ArtistProfiles.IgnoreQueryFilters().AnyAsync(profile => profile.StageName == stageName, cancellationToken))
                return "That stage name is already in use.";
        }

        var destinationRoles = await _users.GetRolesAsync(destination);
        var transferred = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        if (needsArtist && destination.ArtistProfile == null)
        {
            if (!destinationRoles.Contains(RoleNames.Artist))
            {
                var roleResult = await _users.AddToRoleAsync(destination, RoleNames.Artist);
                if (!roleResult.Succeeded) return "The destination Artist role could not be added.";
                _db.RecordAdmin(initiatedByUserId, "Artist role granted", "Account", destination.Id, input.AuditReason);
            }
            destination.ArtistProfile = new ArtistProfile
            {
                UserId = destination.Id,
                StageName = input.NewArtistStageName!.Trim(),
                Status = ArtistStatus.Pending
            };
            _db.ArtistProfiles.Add(destination.ArtistProfile);
        }

        foreach (var track in tracks) track.UploaderId = destination.Id;
        foreach (var release in releases) release.OwnerId = destination.Id;
        transferred["tracks"] = tracks.Select(track => track.Id.ToString()).ToList();
        transferred["releases"] = releases.Select(release => release.Id.ToString()).ToList();

        var playlists = await _db.Playlists.IgnoreQueryFilters().Where(item => item.OwnerId == source.Id).ToListAsync(cancellationToken);
        var folders = await _db.Folders.IgnoreQueryFilters().Where(item => item.OwnerId == source.Id).ToListAsync(cancellationToken);
        foreach (var playlist in playlists) playlist.OwnerId = destination.Id;
        foreach (var folder in folders) folder.OwnerId = destination.Id;
        transferred["playlists"] = playlists.Select(item => item.Id.ToString()).ToList();
        transferred["folders"] = folders.Select(item => item.Id.ToString()).ToList();

        var likes = await _db.TrackLikes.IgnoreQueryFilters().Where(item => item.UserId == source.Id).ToListAsync(cancellationToken);
        foreach (var like in likes)
        {
            var existing = await _db.TrackLikes.IgnoreQueryFilters().FirstOrDefaultAsync(item => item.UserId == destination.Id && item.TrackId == like.TrackId, cancellationToken);
            if (existing == null)
            {
                like.UserId = destination.Id;
            }
            else
            {
                if (like.LikedAt < existing.LikedAt) existing.LikedAt = like.LikedAt;
                _db.TrackLikes.Remove(like);
            }
        }
        transferred["likes"] = likes.Select(item => item.Id.ToString()).ToList();

        var plays = await _db.TrackPlays.IgnoreQueryFilters().Where(item => item.UserId == source.Id).ToListAsync(cancellationToken);
        foreach (var play in plays) play.UserId = destination.Id;
        transferred["plays"] = plays.Select(item => item.Id.ToString()).ToList();

        // UserId is part of both save keys. Insert or merge at the destination
        // and remove the old row within the same transaction.
        var savedReleases = await _db.LibrarySavedReleases.IgnoreQueryFilters().Where(item => item.UserId == source.Id).ToListAsync(cancellationToken);
        foreach (var saved in savedReleases)
        {
            var existing = await _db.LibrarySavedReleases.IgnoreQueryFilters().FirstOrDefaultAsync(item => item.UserId == destination.Id && item.ReleaseId == saved.ReleaseId, cancellationToken);
            if (existing == null)
            {
                _db.LibrarySavedReleases.Add(new LibrarySavedRelease
                {
                    UserId = destination.Id, ReleaseId = saved.ReleaseId, SavedAt = saved.SavedAt
                });
            }
            else
            {
                if (saved.SavedAt < existing.SavedAt) existing.SavedAt = saved.SavedAt;
            }
            _db.LibrarySavedReleases.Remove(saved);
        }
        transferred["savedReleases"] = savedReleases.Select(item => item.ReleaseId.ToString()).ToList();

        var savedArtists = await _db.LibrarySavedArtists.IgnoreQueryFilters().Where(item => item.UserId == source.Id).ToListAsync(cancellationToken);
        foreach (var saved in savedArtists)
        {
            if (source.ArtistProfile?.Id == saved.ArtistProfileId)
            {
                _db.LibrarySavedArtists.Remove(saved);
                continue;
            }
            var existing = await _db.LibrarySavedArtists.IgnoreQueryFilters().FirstOrDefaultAsync(item => item.UserId == destination.Id && item.ArtistProfileId == saved.ArtistProfileId, cancellationToken);
            if (existing == null)
            {
                _db.LibrarySavedArtists.Add(new LibrarySavedArtist
                {
                    UserId = destination.Id, ArtistProfileId = saved.ArtistProfileId, SavedAt = saved.SavedAt
                });
            }
            else
            {
                if (saved.SavedAt < existing.SavedAt) existing.SavedAt = saved.SavedAt;
            }
            _db.LibrarySavedArtists.Remove(saved);
        }
        transferred["savedArtists"] = savedArtists.Select(item => item.ArtistProfileId.ToString()).ToList();

        var dedications = await _db.Dedications.IgnoreQueryFilters()
            .Where(item => item.FromUserId == source.Id).ToListAsync(cancellationToken);
        foreach (var dedication in dedications) dedication.FromUserId = destination.Id;
        transferred["dedications"] = dedications.Select(item => item.Id.ToString()).ToList();

        var reportIds = await _db.TakedownReports.IgnoreQueryFilters().Where(item => item.ReporterUserId == source.Id)
            .Select(item => item.Id).ToListAsync(cancellationToken);
        var dedicationReportIds = await _db.DedicationReports.IgnoreQueryFilters().Where(item => item.ReporterUserId == source.Id)
            .Select(item => item.Id).ToListAsync(cancellationToken);
        transferred["takedownReportsRetainedWithOriginalReporter"] = reportIds.Select(id => id.ToString()).ToList();
        transferred["dedicationReportsRetainedWithOriginalReporter"] = dedicationReportIds.Select(id => id.ToString()).ToList();

        await _db.SaveChangesAsync(cancellationToken);
        _db.RecordAdmin(initiatedByUserId, "Content transferred", "Account", source.Id, input.AuditReason, destination.Id);
        _db.AdminAccountTransfers.Add(new AdminAccountTransfer
        {
            SourceUserId = source.Id,
            DestinationUserId = destination.Id,
            InitiatedByUserId = initiatedByUserId,
            CreatedAt = DateTime.UtcNow,
            DetailsJson = JsonSerializer.Serialize(transferred)
        });
        await _db.SaveChangesAsync(cancellationToken);
        var stampResult = await _users.UpdateSecurityStampAsync(source);
        if (!stampResult.Succeeded) return "The archived account session could not be revoked; the transfer was not saved.";
        await transaction.CommitAsync(cancellationToken);
        return null;
    }
}

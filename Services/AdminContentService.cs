using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class AdminContentService
{
    private const int PageLimit = 20;
    private readonly ApplicationDbContext _db;

    private readonly NotificationService _notifications;
    public AdminContentService(ApplicationDbContext db, NotificationService notifications)
    {
        _db = db;
        _notifications = notifications;
    }

    public async Task<AdminContentPageViewModel> GetContentAsync(string? type, bool includeDeleted, string? search = null, CancellationToken cancellationToken = default, int pageNumber = 1)
    {
        pageNumber = Math.Clamp(pageNumber, 1, 1000000);
        var normalizedType = NormalizeType(type);
        var normalizedSearch = search?.Trim();
        var rows = new List<AdminContentRowViewModel>();
        var owners = new HashSet<string>(StringComparer.Ordinal);

        switch (normalizedType)
        {
            case "tracks":
                rows = await _db.Tracks.IgnoreQueryFilters().AsNoTracking()
                    .Where(track => track.OwnerDeletedAt == null && (includeDeleted || track.AdminDeletedAt == null)
                        && (string.IsNullOrEmpty(normalizedSearch) || track.Title.Contains(normalizedSearch)
                            || (track.Description != null && track.Description.Contains(normalizedSearch))
                            || (track.Genre != null && track.Genre.Contains(normalizedSearch))))
                    .OrderByDescending(track => track.UploadedAt).ThenByDescending(track => track.Id)
                    .Skip((pageNumber - 1) * PageLimit).Take(PageLimit + 1)
                    .Select(track => new AdminContentRowViewModel
                    {
                        Type = normalizedType,
                        Id = track.Id,
                        Title = track.Title,
                        Description = track.Description,
                        Owner = track.UploaderId,
                        Genre = track.Genre,
                        FeaturedArtists = track.FeaturedArtists,
                        Visibility = track.Visibility,
                        TakenDown = track.ActiveTakedownReportId != null,
                        IsDeleted = track.AdminDeletedAt != null
                    }).ToListAsync(cancellationToken);
                break;
            case "releases":
                rows = await _db.Releases.IgnoreQueryFilters().AsNoTracking()
                    .Where(release => (includeDeleted || release.AdminDeletedAt == null)
                        && (string.IsNullOrEmpty(normalizedSearch) || release.Title.Contains(normalizedSearch)))
                    .OrderByDescending(release => release.CreatedAt).ThenByDescending(release => release.Id)
                    .Skip((pageNumber - 1) * PageLimit).Take(PageLimit + 1)
                    .Select(release => new AdminContentRowViewModel
                    {
                        Type = normalizedType,
                        Id = release.Id,
                        Title = release.Title,
                        Owner = release.OwnerId,
                        ReleaseType = release.ReleaseType,
                        Year = release.Year,
                        CustomTypeName = release.CustomTypeName,
                        IsDeleted = release.AdminDeletedAt != null
                    }).ToListAsync(cancellationToken);
                break;
            case "playlists":
                rows = await _db.Playlists.IgnoreQueryFilters().AsNoTracking()
                    .Where(playlist => (includeDeleted || playlist.AdminDeletedAt == null)
                        && (string.IsNullOrEmpty(normalizedSearch) || playlist.Name.Contains(normalizedSearch)
                            || (playlist.Description != null && playlist.Description.Contains(normalizedSearch))))
                    .OrderByDescending(playlist => playlist.CreatedAt).ThenByDescending(playlist => playlist.Id)
                    .Skip((pageNumber - 1) * PageLimit).Take(PageLimit + 1)
                    .Select(playlist => new AdminContentRowViewModel
                    {
                        Type = normalizedType,
                        Id = playlist.Id,
                        Title = playlist.Name,
                        Description = playlist.Description,
                        Owner = playlist.OwnerId,
                        IsPublic = playlist.IsPublic,
                        IsDeleted = playlist.AdminDeletedAt != null
                    }).ToListAsync(cancellationToken);
                break;
            case "folders":
                rows = await _db.Folders.IgnoreQueryFilters().AsNoTracking()
                    .Where(folder => (includeDeleted || folder.AdminDeletedAt == null)
                        && (string.IsNullOrEmpty(normalizedSearch) || folder.Name.Contains(normalizedSearch)))
                    .OrderByDescending(folder => folder.CreatedAt).ThenByDescending(folder => folder.Id)
                    .Skip((pageNumber - 1) * PageLimit).Take(PageLimit + 1)
                    .Select(folder => new AdminContentRowViewModel
                    {
                        Type = normalizedType,
                        Id = folder.Id,
                        Title = folder.Name,
                        Owner = folder.OwnerId,
                        IsDeleted = folder.AdminDeletedAt != null
                    }).ToListAsync(cancellationToken);
                break;
            case "dedications":
                rows = await _db.Dedications.IgnoreQueryFilters().AsNoTracking()
                    .Where(dedication => dedication.OwnerDeletedAt == null && (includeDeleted || dedication.AdminDeletedAt == null)
                        && (string.IsNullOrEmpty(normalizedSearch) || dedication.Message.Contains(normalizedSearch)
                            || dedication.FromName.Contains(normalizedSearch) || dedication.ToName.Contains(normalizedSearch)))
                    .OrderByDescending(dedication => dedication.CreatedAt).ThenByDescending(dedication => dedication.Id)
                    .Skip((pageNumber - 1) * PageLimit).Take(PageLimit + 1)
                    .Select(dedication => new AdminContentRowViewModel
                    {
                        Type = normalizedType,
                        Id = dedication.Id,
                        Title = dedication.Message,
                        Owner = dedication.FromUserId ?? string.Empty,
                        FromName = dedication.FromName,
                        ToName = dedication.ToName,
                        IsAnonymous = dedication.IsAnonymous,
                        IsHidden = dedication.IsHidden,
                        IsDeleted = dedication.AdminDeletedAt != null
                    }).ToListAsync(cancellationToken);
                break;
        }

        var more = rows.Count > PageLimit;
        if (more) rows.RemoveAt(PageLimit);
        foreach (var row in rows)
            if (!string.IsNullOrEmpty(row.Owner)) owners.Add(row.Owner);

        var accountNames = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(user => owners.Contains(user.Id))
            .Select(user => new { user.Id, user.FullName, user.Email })
            .ToDictionaryAsync(user => user.Id, user => string.IsNullOrWhiteSpace(user.FullName) ? user.Email ?? user.Id : user.FullName, cancellationToken);
        foreach (var row in rows)
            if (accountNames.TryGetValue(row.Owner, out var ownerName)) row.Owner = ownerName;

        return new AdminContentPageViewModel { Type = normalizedType, Search = normalizedSearch, IncludeDeleted = includeDeleted,
            Items = rows, HasMore = more, PageNumber = pageNumber };
    }

    public async Task<string?> UpdateAsync(AdminContentEditViewModel input, string actor, CancellationToken cancellationToken = default)
    {
        var type = NormalizeType(input.Type);
        if (type != input.Type.Trim().ToLowerInvariant()) return "Choose a valid content type.";

        var action = "Metadata updated";
        switch (type)
        {
            case "tracks":
                var track = await _db.Tracks.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == input.Id, cancellationToken);
                if (track == null) return "That track could not be found.";
                if (track.OwnerDeletedAt != null) return "This track is in artist trash.";
                if (track.ActiveTakedownReportId != null) return "Restore this track in Reports before editing it.";
                if (string.IsNullOrWhiteSpace(input.Title)) return "A track title is required.";
                track.Title = input.Title.Trim();
                track.Description = Normalize(input.Description);
                track.Genre = Normalize(input.Genre);
                track.FeaturedArtists = Normalize(input.FeaturedArtists);
                if (input.Visibility is { } visibility)
                {
                    if (!Enum.IsDefined(visibility)) return "Choose a valid track visibility.";
                    var firstPublication = visibility == TrackVisibility.Public
                        && track.Visibility != TrackVisibility.Public && track.FirstPublishedAt == null;
                    if (visibility != track.Visibility) action = $"Track visibility set to {visibility}";
                    track.Visibility = visibility;
                    if (firstPublication)
                    {
                        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
                        _db.RecordAdmin(actor, "Track published", type, input.Id, input.AuditReason);
                        await _db.SaveChangesAsync(cancellationToken);
                        await _notifications.AddFirstPublicationAsync(track.Id, cancellationToken);
                        await _db.SaveChangesAsync(cancellationToken);
                        await transaction.CommitAsync(cancellationToken);
                        return null;
                    }
                }
                break;
            case "releases":
                var release = await _db.Releases.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == input.Id, cancellationToken);
                if (release == null) return "That release could not be found.";
                if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Trim().Length > 80) return "A release title of 80 characters or fewer is required.";
                if (input.Year is null or < 1900 or > 2200) return "Enter a valid release year.";
                if (input.ReleaseType is not { } releaseType || !Enum.IsDefined(releaseType)) return "Choose a valid release type.";
                release.Title = input.Title.Trim();
                release.ReleaseType = releaseType;
                release.Year = input.Year!.Value;
                release.CustomTypeName = Normalize(input.CustomTypeName);
                break;
            case "playlists":
                var playlist = await _db.Playlists.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == input.Id, cancellationToken);
                if (playlist == null) return "That playlist could not be found.";
                if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Trim().Length > 100) return "A playlist name of 100 characters or fewer is required.";
                if (input.IsPublic is null) return "Choose whether the playlist is public.";
                playlist.Name = input.Title.Trim();
                playlist.Description = Normalize(input.Description);
                if (playlist.IsPublic != input.IsPublic.Value)
                    action = input.IsPublic.Value ? "Playlist made public" : "Playlist made private";
                playlist.IsPublic = input.IsPublic.Value;
                break;
            case "folders":
                var folder = await _db.Folders.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == input.Id, cancellationToken);
                if (folder == null) return "That folder could not be found.";
                if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Trim().Length > 40) return "A folder name of 40 characters or fewer is required.";
                folder.Name = input.Title.Trim();
                break;
            case "dedications":
                var dedication = await _db.Dedications.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.OwnerDeletedAt == null && item.Id == input.Id, cancellationToken);
                if (dedication == null) return "That dedication could not be found.";
                if (string.IsNullOrWhiteSpace(input.FromName) || string.IsNullOrWhiteSpace(input.ToName) || string.IsNullOrWhiteSpace(input.Message))
                    return "A sender, recipient, and message are required.";
                if (input.IsAnonymous is null || input.IsHidden is null) return "Choose the dedication visibility options.";
                dedication.FromName = input.FromName.Trim();
                dedication.ToName = input.ToName.Trim();
                dedication.Message = input.Message.Trim();
                dedication.IsAnonymous = input.IsAnonymous.Value;
                if (dedication.IsHidden != input.IsHidden.Value)
                    action = input.IsHidden.Value ? "Dedication hidden" : "Dedication unhidden";
                dedication.IsHidden = input.IsHidden.Value;
                break;
            default:
                return "Choose a valid content type.";
        }

        if (_db.ChangeTracker.HasChanges())
            _db.RecordAdmin(actor, action, type, input.Id, input.AuditReason);
        await _db.SaveChangesAsync(cancellationToken);
        return null;
    }

    public async Task<string?> SetDeletedAsync(string? type, int id, bool deleted, string actor, string? auditReason = null, CancellationToken cancellationToken = default)
    {
        var kind = NormalizeType(type);
        if (kind != type?.Trim().ToLowerInvariant()) return "Choose a valid content type.";
        switch (kind)
        {
            case "tracks":
                var track = await _db.Tracks.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
                if (track == null) return "That track could not be found.";
                if (track.OwnerDeletedAt != null) return "This track is in artist trash.";
                track.AdminDeletedAt = deleted ? track.AdminDeletedAt ?? DateTime.UtcNow : null;
                break;
            case "releases":
                var release = await _db.Releases.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
                if (release == null) return "That release could not be found.";
                release.AdminDeletedAt = deleted ? release.AdminDeletedAt ?? DateTime.UtcNow : null;
                break;
            case "playlists":
                var playlist = await _db.Playlists.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
                if (playlist == null) return "That playlist could not be found.";
                playlist.AdminDeletedAt = deleted ? playlist.AdminDeletedAt ?? DateTime.UtcNow : null;
                break;
            case "folders":
                var folder = await _db.Folders.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
                if (folder == null) return "That folder could not be found.";
                folder.AdminDeletedAt = deleted ? folder.AdminDeletedAt ?? DateTime.UtcNow : null;
                break;
            case "dedications":
                var dedication = await _db.Dedications.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.OwnerDeletedAt == null && item.Id == id, cancellationToken);
                if (dedication == null) return "That dedication could not be found.";
                dedication.AdminDeletedAt = deleted ? dedication.AdminDeletedAt ?? DateTime.UtcNow : null;
                break;
            default:
                return "Choose a valid content type.";
        }

        if (_db.ChangeTracker.HasChanges())
            _db.RecordAdmin(actor, deleted ? "Content archived" : "Content restored", kind, id, auditReason);
        await _db.SaveChangesAsync(cancellationToken);
        return null;
    }

    private static string NormalizeType(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "track" or "tracks" => "tracks",
        "release" or "releases" => "releases",
        "playlist" or "playlists" => "playlists",
        "folder" or "folders" => "folders",
        "dedication" or "dedications" => "dedications",
        _ => "tracks"
    };

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

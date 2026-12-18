using IskolarTunes.Data;
using IskolarTunes.Models;
using System.Data;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class AdminManagementService
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    private readonly Microsoft.AspNetCore.Identity.UI.Services.IEmailSender? _sender;

    public AdminManagementService(ApplicationDbContext db, UserManager<ApplicationUser> users,
        Microsoft.AspNetCore.Identity.UI.Services.IEmailSender? sender = null)
    {
        _sender = sender;
        _db = db;
        _users = users;
    }

    public async Task<AdminUsersViewModel> GetUsersAsync(string? search, CancellationToken cancellationToken = default,
        int pageNumber = 1, string? status = null, string? role = null, string? sourceSearch = null,
        string? destinationSearch = null, int sourcePage = 1, int destinationPage = 1)
    {
        const int limit = 20;
        const int choices = 15;
        pageNumber = Math.Clamp(pageNumber, 1, 1000000);
        sourcePage = Math.Clamp(sourcePage, 1, 1000000);
        destinationPage = Math.Clamp(destinationPage, 1, 1000000);

        IQueryable<ApplicationUser> Matching(string? term)
        {
            var users = _db.Users.AsNoTracking().IgnoreQueryFilters();
            term = term?.Trim();
            return string.IsNullOrEmpty(term) ? users : users.Where(u =>
                u.Id == term || u.FullName.Contains(term) || (u.Email != null && u.Email.Contains(term))
                || (u.ArtistProfile != null && u.ArtistProfile.StageName.Contains(term)));
        }

        var query = Matching(search);
        query = status switch
        {
            "active" => query.Where(u => u.AdminArchivedAt == null && u.AdminSuspendedAt == null),
            "archived" => query.Where(u => u.AdminArchivedAt != null),
            "suspended" => query.Where(u => u.AdminArchivedAt == null && u.AdminSuspendedAt != null),
            _ => query
        };
        var memberships = from m in _db.UserRoles
                          join r in _db.Roles on m.RoleId equals r.Id
                          select new { m.UserId, r.Name };
        if (role is RoleNames.Admin or RoleNames.Listener or RoleNames.Artist)
            query = query.Where(u => memberships.Any(m => m.UserId == u.Id && m.Name == role));

        var rows = await query.OrderBy(u => u.FullName).ThenBy(u => u.Email).ThenBy(u => u.Id)
            .Skip((pageNumber - 1) * limit).Take(limit + 1)
            .Select(u => new AdminUserRowViewModel
            {
                Id = u.Id, FullName = u.FullName, Email = u.Email, CreatedAt = u.CreatedAt,
                StageName = u.ArtistProfile == null ? null : u.ArtistProfile.StageName,
                IsSuspended = u.AdminSuspendedAt != null, IsArchived = u.AdminArchivedAt != null
            }).ToListAsync(cancellationToken);
        var more = rows.Count > limit;
        if (more) rows.RemoveAt(limit);
        var ids = rows.Select(u => u.Id).ToArray();
        var pageRoles = await memberships.Where(m => ids.Contains(m.UserId)).ToListAsync(cancellationToken);
        var rolesByUser = pageRoles.ToLookup(m => m.UserId, m => m.Name);
        foreach (var row in rows)
        {
            var roles = rolesByUser[row.Id];
            row.Roles = string.Join(", ", roles.Order(StringComparer.OrdinalIgnoreCase));
            row.IsAdmin = roles.Contains(RoleNames.Admin);
            row.IsListener = roles.Contains(RoleNames.Listener);
            row.IsArtist = roles.Contains(RoleNames.Artist);
        }

        Task<List<AdminUserChoiceViewModel>> Options(IQueryable<ApplicationUser> users, int page, bool archived) =>
            users.OrderBy(u => u.FullName).ThenBy(u => u.Email).ThenBy(u => u.Id)
                .Skip((page - 1) * choices).Take(choices + 1)
                .Select(u => new AdminUserChoiceViewModel
                {
                    Id = u.Id, Label = u.FullName + " (" + (u.Email ?? u.Id) + ")",
                    IsArchived = archived, IsActive = !archived
                }).ToListAsync(cancellationToken);

        var sources = await Options(Matching(sourceSearch).Where(u => u.AdminArchivedAt != null), sourcePage, true);
        var destinations = await Options(Matching(destinationSearch)
            .Where(u => u.AdminArchivedAt == null && u.AdminSuspendedAt == null), destinationPage, false);
        return new AdminUsersViewModel
        {
            Search = search?.Trim(), Status = status, Role = role, Users = rows,
            PageNumber = pageNumber, HasMore = more, SourceSearch = sourceSearch, DestinationSearch = destinationSearch,
            SourcePage = sourcePage, DestinationPage = destinationPage,
            MoreSources = sources.Count > choices, MoreDestinations = destinations.Count > choices,
            TransferAccounts = sources.Take(choices).Concat(destinations.Take(choices)).ToList()
        };
    }

    public async Task<string?> UpdateUserAsync(AdminUserUpdateViewModel input, string actingAdminId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var user = await _db.Users.IgnoreQueryFilters()
            .Include(candidate => candidate.ArtistProfile)
            .SingleOrDefaultAsync(candidate => candidate.Id == input.UserId, cancellationToken);
        if (user == null) return "That account could not be found.";
        if (user.Id == actingAdminId) return "You cannot change your own account from the admin page.";

        var existingRoles = await _users.GetRolesAsync(user);
        var isAdmin = existingRoles.Contains(RoleNames.Admin);
        if (isAdmin && (input.IsListener != existingRoles.Contains(RoleNames.Listener)
            || input.IsArtist != existingRoles.Contains(RoleNames.Artist)))
        {
            return "Admin account roles cannot be changed here.";
        }

        if (!isAdmin && !input.IsListener && !input.IsArtist)
            return "An account must retain at least one of the Listener or Artist roles.";

        if (input.IsArtist)
        {
            var stageName = input.StageName?.Trim();
            if (user.ArtistProfile == null && string.IsNullOrWhiteSpace(stageName))
                return "Enter a stage name before granting the Artist role.";
            if (stageName?.Length > 60)
                return "Stage names must be 60 characters or fewer.";

            if (!string.IsNullOrWhiteSpace(stageName)
                && await _db.ArtistProfiles.IgnoreQueryFilters().AnyAsync(profile => profile.UserId != user.Id
                    && profile.StageName == stageName, cancellationToken))
            {
                return "That stage name is already in use.";
            }
        }

        var wasSuspended = user.AdminSuspendedAt.HasValue;
        var wasArchived = user.AdminArchivedAt.HasValue;
        var oldStage = user.ArtistProfile?.StageName;
        var oldStatus = user.ArtistProfile?.Status;
        var stateChanged = user.AdminSuspendedAt.HasValue != input.IsSuspended
            || user.AdminArchivedAt.HasValue != input.IsArchived;
        var roleChanged = input.IsListener != existingRoles.Contains(RoleNames.Listener)
            || input.IsArtist != existingRoles.Contains(RoleNames.Artist);
        if (isAdmin && stateChanged)
        {
            var otherActiveAdmins = await _db.Users.IgnoreQueryFilters()
                .Where(candidate => candidate.Id != user.Id
                    && candidate.AdminSuspendedAt == null
                    && candidate.AdminArchivedAt == null)
                .Join(_db.UserRoles, candidate => candidate.Id, userRole => userRole.UserId, (candidate, userRole) => userRole)
                .Join(_db.Roles.Where(role => role.Name == RoleNames.Admin), userRole => userRole.RoleId, role => role.Id, (userRole, role) => userRole)
                .AnyAsync(cancellationToken);
            if (!otherActiveAdmins)
                return "The last active admin account cannot be suspended or archived.";
        }

        if (!wasSuspended && input.IsSuspended && string.IsNullOrWhiteSpace(input.AuditReason))
            return "Enter a reason to share with the suspended account.";

        var desiredRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (input.IsListener) desiredRoles.Add(RoleNames.Listener);
        if (input.IsArtist) desiredRoles.Add(RoleNames.Artist);
        if (isAdmin) desiredRoles.UnionWith(existingRoles);

        foreach (var role in existingRoles.Where(role => role is RoleNames.Listener or RoleNames.Artist && !desiredRoles.Contains(role)))
        {
            var result = await _users.RemoveFromRoleAsync(user, role);
            if (!result.Succeeded) return "The role update could not be saved.";
        }
        foreach (var role in desiredRoles.Where(role => role is RoleNames.Listener or RoleNames.Artist && !existingRoles.Contains(role)))
        {
            var result = await _users.AddToRoleAsync(user, role);
            if (!result.Succeeded) return "The role update could not be saved.";
        }

        if (input.IsArtist)
        {
            if (user.ArtistProfile == null)
            {
                user.ArtistProfile = new ArtistProfile
                {
                    UserId = user.Id,
                    StageName = input.StageName!.Trim(),
                    Status = ArtistStatus.Pending
                };
                _db.ArtistProfiles.Add(user.ArtistProfile);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(input.StageName))
                    user.ArtistProfile.StageName = input.StageName.Trim();
                if (user.ArtistProfile.Status == ArtistStatus.Pending && oldStage != user.ArtistProfile.StageName
                    && user.ArtistProfile.SubmissionId != null)
                    user.ArtistProfile.SubmissionId = Guid.NewGuid();
                // Editing an account must never resubmit an application on the artist's behalf.
                if (!existingRoles.Contains(RoleNames.Artist))
                {
                    user.ArtistProfile.Status = ArtistStatus.Pending;
                    user.ArtistProfile.IsVerified = false;
                    user.ArtistProfile.SubmissionId = null;
                    user.ArtistProfile.SubmittedAt = null;
                }
            }
        }
        else if (user.ArtistProfile != null && existingRoles.Contains(RoleNames.Artist))
        {
            // Self-reactivation is reserved for an artist's voluntary deactivation.
            user.ArtistProfile.Status = ArtistStatus.RoleRemoved;
            user.ArtistProfile.IsVerified = false;
        }

        user.AdminSuspendedAt = input.IsSuspended ? user.AdminSuspendedAt ?? DateTime.UtcNow : null;
        user.AdminArchivedAt = input.IsArchived ? user.AdminArchivedAt ?? DateTime.UtcNow : null;

        var updateResult = await _users.UpdateAsync(user);
        if (!updateResult.Succeeded) return "The account update could not be saved.";
        if (stateChanged || roleChanged)
        {
            var stampResult = await _users.UpdateSecurityStampAsync(user);
            if (!stampResult.Succeeded) return "The account session could not be revoked; no changes were saved.";
        }

        void Record(string action) => _db.RecordAdmin(actingAdminId, action, "Account", user.Id, input.AuditReason);
        if (wasSuspended != input.IsSuspended) Record(input.IsSuspended ? "Account suspended" : "Suspension lifted");
        if (wasArchived != input.IsArchived) Record(input.IsArchived ? "Account archived" : "Account restored");
        foreach (var role in new[] { RoleNames.Artist, RoleNames.Listener })
        {
            if (existingRoles.Contains(role) != desiredRoles.Contains(role))
                Record(desiredRoles.Contains(role) ? $"{role} role granted" : $"{role} role removed");
        }
        if (user.ArtistProfile is { } profile)
        {
            if (oldStatus != profile.Status) Record($"Artist status set to {profile.Status}");
            if (oldStage != null && oldStage != profile.StageName) Record("Stage name changed");
        }
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (wasSuspended != input.IsSuspended && user.EmailConfirmed && !string.IsNullOrWhiteSpace(user.Email) && _sender != null)
        {
            var message = input.IsSuspended
                ? "Your account was suspended. Reason: " + System.Net.WebUtility.HtmlEncode(input.AuditReason!.Trim())
                : "Your account suspension was lifted.";
            await _sender.SendEmailAsync(user.Email, "IskolarTunes account status", message);
        }
        return null;
    }
}

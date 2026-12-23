using System.Text.Json;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace IskolarTunes.Tests;

public sealed class AdminManagementTests
{
    [Fact]
    public async Task AdminContentService_ArchivesAndRestoresTrackWithoutDeletingIt()
    {
        var services = CreateServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var owner = new ApplicationUser { Id = "artist", FullName = "Artist" };
        var profile = new ArtistProfile { UserId = owner.Id, User = owner, StageName = "Stage", Status = ArtistStatus.Approved };
        owner.ArtistProfile = profile;
        var track = new Track
        {
            Id = 10,
            Title = "Song",
            UploaderId = owner.Id,
            Uploader = owner,
            AudioFilePath = "song.mp3",
            FileFormat = "mp3"
        };
        db.Users.Add(owner);
        db.ArtistProfiles.Add(profile);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();

        var content = new AdminContentService(db, new NotificationService(db));
        Assert.Null(await content.SetDeletedAsync("tracks", track.Id, true, "admin"));
        Assert.Empty(await db.Tracks.ToListAsync());
        Assert.Null(await content.SetDeletedAsync("tracks", track.Id, true, "admin"));
        Assert.Single(await db.AdminAuditEntries.ToListAsync());

        var archived = await content.GetContentAsync("tracks", includeDeleted: true);
        Assert.Single(archived.Items);
        Assert.True(archived.Items[0].IsDeleted);
        Assert.Equal("Song", archived.Items[0].Title);

        Assert.Null(await content.SetDeletedAsync("tracks", track.Id, false, "admin"));
        Assert.Single(await db.Tracks.ToListAsync());
        Assert.Equal(new[] { "Content archived", "Content restored" },
            await db.AdminAuditEntries.OrderBy(e => e.Id).Select(e => e.Action).ToArrayAsync());
        Assert.Equal("song.mp3", (await db.Tracks.SingleAsync()).AudioFilePath);
    }

    [Fact]
    public async Task AdminContentService_RejectsInvalidMetadataWithoutSaving()
    {
        var services = CreateServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var owner = new ApplicationUser { Id = "artist", FullName = "Artist" };
        var track = new Track
        {
            Id = 11,
            Title = "Original",
            UploaderId = owner.Id,
            Uploader = owner,
            AudioFilePath = "song.mp3",
            FileFormat = "mp3"
        };
        db.Users.Add(owner);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();

        var error = await new AdminContentService(db, new NotificationService(db)).UpdateAsync(new AdminContentEditViewModel
        {
            Type = "tracks",
            Id = track.Id,
            Title = "  "
        }, "admin");

        Assert.Equal("A track title is required.", error);
        Assert.Empty(await db.AdminAuditEntries.ToListAsync());
        Assert.Equal("Original", (await db.Tracks.IgnoreQueryFilters().SingleAsync()).Title);
    }

    [Fact]
    public async Task AdminManagementService_PreventsSuspendingTheLastActiveAdmin()
    {
        var services = CreateServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await roleManager.CreateAsync(new IdentityRole(RoleNames.Admin));
        var admin = new ApplicationUser { Id = "admin", UserName = "admin", Email = "admin@example.test", FullName = "Admin" };
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        await userManager.AddToRoleAsync(admin, RoleNames.Admin);

        var error = await new AdminManagementService(db, userManager).UpdateUserAsync(new AdminUserUpdateViewModel
        {
            UserId = admin.Id,
            IsSuspended = true
        }, "another-admin");

        Assert.Equal("The last active admin account cannot be suspended or archived.", error);
        Assert.Null((await db.Users.IgnoreQueryFilters().SingleAsync()).AdminSuspendedAt);
    }

    [Fact]
    public async Task AdminManagementService_OffersArchivedSourcesAndActiveDestinations()
    {
        var services = CreateServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Users.AddRange(
            new ApplicationUser { Id = "source", UserName = "source", FullName = "Archived", AdminArchivedAt = DateTime.UtcNow },
            new ApplicationUser { Id = "destination", UserName = "destination", FullName = "Active" },
            new ApplicationUser { Id = "suspended", UserName = "suspended", FullName = "Suspended", AdminSuspendedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var model = await new AdminManagementService(db, scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>())
            .GetUsersAsync(null);

        Assert.Contains(model.TransferAccounts, account => account.Id == "source" && account.IsArchived);
        Assert.Contains(model.TransferAccounts, account => account.Id == "destination" && account.IsActive);
        Assert.DoesNotContain(model.TransferAccounts, account => account.Id == "suspended");
    }

    [Fact]
    public async Task AccountTransferService_MovesContentAndActivityAndMergesDuplicateLikesAndSaves()
    {
        var services = CreateServices();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var source = new ApplicationUser { Id = "source", UserName = "source", Email = "source@example.test", FullName = "Source", AdminArchivedAt = DateTime.UtcNow };
        var destination = new ApplicationUser { Id = "destination", UserName = "destination", Email = "destination@example.test", FullName = "Destination" };
        var profile = new ArtistProfile
        {
            UserId = destination.Id,
            User = destination,
            StageName = "Destination Artist",
            Status = ArtistStatus.Approved
        };
        destination.ArtistProfile = profile;
        var track = new Track
        {
            Id = 12,
            Title = "Transferred track",
            UploaderId = source.Id,
            Uploader = source,
            AudioFilePath = "song.mp3",
            FileFormat = "mp3"
        };
        var release = new Release { Id = 13, OwnerId = source.Id, Title = "Transferred release", Owner = source };
        var playlist = new Playlist { Id = 14, OwnerId = source.Id, Name = "Transferred playlist", Owner = source };
        var folder = new Folder { Id = 15, OwnerId = source.Id, Name = "Transferred folder", Owner = source };
        var oldLike = new TrackLike { Id = 16, TrackId = track.Id, Track = track, UserId = source.Id, LikedAt = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) };
        var destinationLike = new TrackLike { Id = 17, TrackId = track.Id, Track = track, UserId = destination.Id, LikedAt = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc) };
        var play = new TrackPlay { Id = 18, TrackId = track.Id, Track = track, UserId = source.Id, PlayedAt = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc) };
        var savedRelease = new LibrarySavedRelease { UserId = source.Id, ReleaseId = release.Id, Release = release, SavedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        var destinationSavedRelease = new LibrarySavedRelease { UserId = destination.Id, ReleaseId = release.Id, Release = release, SavedAt = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc) };
        var dedication = new Dedication { Id = 19, FromUserId = source.Id, FromUser = source, FromName = "Source name", ToName = "Recipient", Message = "A note" };

        db.Users.AddRange(source, destination);
        db.ArtistProfiles.Add(profile);
        db.Tracks.Add(track);
        db.Releases.Add(release);
        db.Playlists.Add(playlist);
        db.Folders.Add(folder);
        db.TrackLikes.AddRange(oldLike, destinationLike);
        db.TrackPlays.Add(play);
        db.LibrarySavedReleases.AddRange(savedRelease, destinationSavedRelease);
        db.Dedications.Add(dedication);
        await db.SaveChangesAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var transfer = new AdminAccountTransferService(db, userManager);
        var request = new AdminAccountTransferViewModel
        {
            SourceUserId = source.Id,
            DestinationUserId = destination.Id
        };
        Assert.NotNull(await transfer.TransferAsync(request, "admin"));
        request.Confirmation = "TRANSFER";
        Assert.NotNull(await transfer.TransferAsync(request, "admin"));
        Assert.Empty(await db.AdminAccountTransfers.ToListAsync());
        request.AuditReason = "Owner request";
        Assert.Null(await transfer.TransferAsync(request, "admin"));
        Assert.NotNull(await transfer.TransferAsync(request, "admin"));
        Assert.Equal(destination.Id, (await db.Tracks.IgnoreQueryFilters().SingleAsync()).UploaderId);
        Assert.Equal(destination.Id, (await db.Releases.IgnoreQueryFilters().SingleAsync()).OwnerId);
        Assert.Equal(destination.Id, (await db.Playlists.IgnoreQueryFilters().SingleAsync()).OwnerId);
        Assert.Equal(destination.Id, (await db.Folders.IgnoreQueryFilters().SingleAsync()).OwnerId);
        Assert.Equal(destination.Id, (await db.TrackPlays.IgnoreQueryFilters().SingleAsync()).UserId);
        Assert.Equal(destination.Id, (await db.Dedications.IgnoreQueryFilters().SingleAsync()).FromUserId);
        var mergedLike = await db.TrackLikes.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(destination.Id, mergedLike.UserId);
        Assert.Equal(oldLike.LikedAt, mergedLike.LikedAt);
        var mergedSaved = await db.LibrarySavedReleases.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(destination.Id, mergedSaved.UserId);
        Assert.Equal(savedRelease.SavedAt, mergedSaved.SavedAt);

        var entry = await db.AdminAuditEntries.SingleAsync(e => e.Action == "Content transferred");
        Assert.Equal(source.Id, entry.TargetId);
        Assert.Equal(destination.Id, entry.RelatedId);
        Assert.Equal("admin", entry.ActorId);
        var audit = await db.AdminAccountTransfers.SingleAsync();
        Assert.Equal(source.Id, audit.SourceUserId);
        Assert.Equal(destination.Id, audit.DestinationUserId);
        var transferredIds = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(audit.DetailsJson);
        Assert.NotNull(transferredIds);
        Assert.Contains("18", transferredIds["plays"]);
    }

    [Fact]
    public async Task AccountTransferMovesUniqueLibrarySavesAndKeepsTheEarlierDuplicate()
    {
        await using var provider = CreateServices().BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var source = new ApplicationUser { Id = "old", UserName = "old", AdminArchivedAt = DateTime.UtcNow };
        var destination = new ApplicationUser { Id = "new", UserName = "new" };
        var artist = new ApplicationUser { Id = "third", UserName = "third" };
        var profile = new ArtistProfile { Id = 9, User = artist, StageName = "Third", Status = ArtistStatus.Approved };
        var album = new Release { Id = 12, Owner = artist, Title = "Saved" };
        var other = new Release { Id = 13, Owner = artist, Title = "Both" };
        var earlier = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        db.Users.AddRange(source, destination, artist);
        db.LibrarySavedArtists.Add(new LibrarySavedArtist { User = source, ArtistProfile = profile, SavedAt = earlier });
        db.LibrarySavedReleases.AddRange(
            new LibrarySavedRelease { User = source, Release = album, SavedAt = earlier },
            new LibrarySavedRelease { User = source, Release = other, SavedAt = earlier },
            new LibrarySavedRelease { User = destination, Release = other, SavedAt = earlier.AddDays(1) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new AdminAccountTransferService(db, scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
        var input = new AdminAccountTransferViewModel
        {
            SourceUserId = source.Id, DestinationUserId = destination.Id, AuditReason = "TC-287"
        };
        Assert.NotNull(await service.TransferAsync(input, "admin"));
        Assert.Equal(2, await db.LibrarySavedReleases.IgnoreQueryFilters().CountAsync(x => x.UserId == source.Id));
        input.Confirmation = "TRANSFER";
        Assert.Null(await service.TransferAsync(input, "admin"));
        db.ChangeTracker.Clear();

        var saved = await db.LibrarySavedArtists.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((destination.Id, profile.Id, earlier), (saved.UserId, saved.ArtistProfileId, saved.SavedAt));
        var albums = await db.LibrarySavedReleases.IgnoreQueryFilters().OrderBy(x => x.ReleaseId).ToListAsync();
        Assert.Equal(new[] { album.Id, other.Id }, albums.Select(x => x.ReleaseId));
        Assert.All(albums, x => Assert.Equal((destination.Id, earlier), (x.UserId, x.SavedAt)));
    }

    [Fact]
    public async Task AccountHistorySeparatesRoleAndStateChangesWithoutDuplicatingNoOps()
    {
        await using var provider = CreateServices().BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await roles.CreateAsync(new IdentityRole(RoleNames.Listener));
        await roles.CreateAsync(new IdentityRole(RoleNames.Artist));
        var target = new ApplicationUser { Id = "target", UserName = "student", Email = "student@example.test" };
        Assert.True((await users.CreateAsync(target)).Succeeded);
        Assert.True((await users.AddToRoleAsync(target, RoleNames.Listener)).Succeeded);
        var service = new AdminManagementService(db, users);
        var edit = new AdminUserUpdateViewModel { UserId = target.Id, IsArtist = true, StageName = "Stage",
            IsSuspended = true, IsArchived = true, AuditReason = "  Reviewed  " };
        Assert.Null(await service.UpdateUserAsync(edit, "moderator"));
        Assert.Null(await service.UpdateUserAsync(edit, "moderator"));
        var events = await db.AdminAuditEntries.ToListAsync();
        Assert.Equal(5, events.Count);
        Assert.All(events, e =>
        {
            Assert.Equal("moderator", e.ActorId);
            Assert.Equal(target.Id, e.TargetId);
            Assert.Equal("Reviewed", e.Reason);
            Assert.Equal(DateTimeKind.Utc, e.OccurredUtc.Kind);
        });
        Assert.Contains(events, e => e.Action == "Artist role granted");
        Assert.Contains(events, e => e.Action == "Listener role removed");
        edit.IsArchived = edit.IsSuspended = false;
        Assert.Null(await service.UpdateUserAsync(edit, "moderator"));
        Assert.Equal(7, await db.AdminAuditEntries.CountAsync());
    }

    [Fact]
    public async Task EditingRolesCannotResubmitOrReactivateARejectedApplication()
    {
        await using var provider = CreateServices().BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await roles.CreateAsync(new IdentityRole(RoleNames.Listener));
        await roles.CreateAsync(new IdentityRole(RoleNames.Artist));
        var applicant = new ApplicationUser { Id = "applicant", UserName = "applicant",
            Email = "applicant@example.org", ArtistProfile = new ArtistProfile
            {
                StageName = "Artist", Status = ArtistStatus.Rejected, ReviewNote = "Add credits",
                SubmissionId = Guid.NewGuid(), SubmittedAt = DateTime.UtcNow
            } };
        Assert.True((await users.CreateAsync(applicant)).Succeeded);
        Assert.True((await users.AddToRolesAsync(applicant, [RoleNames.Listener, RoleNames.Artist])).Succeeded);
        var service = new AdminManagementService(db, users);
        var edit = new AdminUserUpdateViewModel { UserId = applicant.Id, IsListener = true, IsArtist = true };
        Assert.Null(await service.UpdateUserAsync(edit, "reviewer"));
        Assert.Equal(ArtistStatus.Rejected, applicant.ArtistProfile.Status);
        Assert.Equal("Add credits", applicant.ArtistProfile.ReviewNote);
        edit.IsArtist = false;
        Assert.Null(await service.UpdateUserAsync(edit, "reviewer"));
        Assert.Equal(ArtistStatus.RoleRemoved, applicant.ArtistProfile.Status);
        edit.IsArtist = true;
        Assert.Null(await service.UpdateUserAsync(edit, "reviewer"));
        Assert.Equal(ArtistStatus.Pending, applicant.ArtistProfile.Status);
        Assert.Null(applicant.ArtistProfile.SubmissionId);
        Assert.False(applicant.ArtistProfile.IsVerified);
    }

    private sealed class Mailbox : Microsoft.AspNetCore.Identity.UI.Services.IEmailSender
    {
        public List<string> Messages { get; } = [];
        public Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            Messages.Add(htmlMessage);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task SuspensionRequiresReasonAndEmailsOnlyOnTransition()
    {
        await using var provider = CreateServices().BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await roles.CreateAsync(new IdentityRole(RoleNames.Listener));
        var user = new ApplicationUser { Id = "target", UserName = "test", EmailConfirmed = true, Email = "test@example.org" };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, RoleNames.Listener)).Succeeded);
        var mail = new Mailbox();
        var service = new AdminManagementService(db, users, mail);
        var input = new AdminUserUpdateViewModel { UserId = user.Id, IsListener = true, IsSuspended = true };
        Assert.NotNull(await service.UpdateUserAsync(input, "admin"));
        Assert.Empty(mail.Messages);
        input.AuditReason = "Review <song>";
        Assert.Null(await service.UpdateUserAsync(input, "admin"));
        Assert.Null(await service.UpdateUserAsync(input, "admin"));
        Assert.Contains("&lt;song&gt;", Assert.Single(mail.Messages));
        input.IsSuspended = false;
        Assert.Null(await service.UpdateUserAsync(input, "admin"));
        Assert.Equal(2, mail.Messages.Count);
    }

    private static ServiceCollection CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(options => options
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        return services;
    }
}

using IskolarTunes.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<AdminAuditEntry> AdminAuditEntries => Set<AdminAuditEntry>();
    public DbSet<IskoSession> IskoSessions => Set<IskoSession>();
    public DbSet<SessionAudition> SessionAuditions => Set<SessionAudition>();

    public DbSet<PlaybackBookmark> PlaybackBookmarks => Set<PlaybackBookmark>();
    public DbSet<PlaylistGuest> PlaylistGuests => Set<PlaylistGuest>();
    public DbSet<SmartMix> SmartMixes => Set<SmartMix>();
    public DbSet<TrackLyrics> Lyrics => Set<TrackLyrics>();
    public DbSet<Track> Tracks => Set<Track>();
    public DbSet<CampusPulseVote> CampusPulseVotes => Set<CampusPulseVote>();
    public DbSet<SongStoryChapter> SongStoryChapters => Set<SongStoryChapter>();
    public DbSet<Playlist> Playlists => Set<Playlist>();
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<FolderItem> FolderItems => Set<FolderItem>();
    public DbSet<LibrarySavedRelease> LibrarySavedReleases => Set<LibrarySavedRelease>();
    public DbSet<LibrarySavedArtist> LibrarySavedArtists => Set<LibrarySavedArtist>();
    public DbSet<PlaylistTrack> PlaylistTracks => Set<PlaylistTrack>();
    public DbSet<TrackMediaRemoval> TrackMediaRemovals => Set<TrackMediaRemoval>();
    public DbSet<TrackLike> TrackLikes { get; set; }
    public DbSet<TrackPlay> TrackPlays { get; set; }
    public DbSet<SecretShelf> SecretShelves => Set<SecretShelf>();
    public DbSet<UserSetting> UserSettings => Set<UserSetting>();
    public DbSet<UserSocialLink> UserSocialLinks => Set<UserSocialLink>();
    public DbSet<DedicationCapsule> DedicationCapsules => Set<DedicationCapsule>();
    public DbSet<DedicationPreference> DedicationPreferences => Set<DedicationPreference>();
    public DbSet<Dedication> Dedications => Set<Dedication>();
    public DbSet<DedicationReport> DedicationReports => Set<DedicationReport>();
    public DbSet<TakedownReport> TakedownReports => Set<TakedownReport>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<TrackGenre> TrackGenres => Set<TrackGenre>();
    public DbSet<Release> Releases => Set<Release>();
    public DbSet<ArtistProfile> ArtistProfiles => Set<ArtistProfile>();
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AdminAccountTransfer> AdminAccountTransfers => Set<AdminAccountTransfer>();

    public DbSet<CollaborationRequest> CollaborationRequests => Set<CollaborationRequest>();
    public DbSet<CollaborationApplication> CollaborationApplications => Set<CollaborationApplication>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<SecretShelf>().HasOne<ApplicationUser>().WithOne()
            .HasForeignKey<SecretShelf>(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PlaybackBookmark>().HasOne<ApplicationUser>().WithOne()
            .HasForeignKey<PlaybackBookmark>(b => b.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PlaylistGuest>(e =>
        {
            e.HasQueryFilter(g => g.Playlist.AdminDeletedAt == null
                && g.Playlist.Owner != null && g.Playlist.Owner.AdminSuspendedAt == null
                && g.Playlist.Owner.AdminArchivedAt == null);
            e.HasOne(g => g.Playlist).WithMany().HasForeignKey(g => g.PlaylistId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(g => g.User).WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(g => new { g.PlaylistId, g.UserId }).IsUnique().HasFilter("[UserId] IS NOT NULL");
            e.HasIndex(g => g.InviteHash).IsUnique().HasFilter("[InviteHash] IS NOT NULL");
        });
        builder.Entity<SmartMix>().HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TrackLyrics>().HasOne<Track>().WithOne().HasForeignKey<TrackLyrics>(l => l.TrackId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<CollaborationRequest>(entity =>
        {
            entity.HasQueryFilter(request => request.Owner.AdminSuspendedAt == null
                && request.Owner.AdminArchivedAt == null);
            entity.HasOne(request => request.Owner).WithMany().HasForeignKey(request => request.OwnerId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(request => new { request.Status, request.CreatedAt });
        });
        builder.Entity<CollaborationApplication>(entity =>
        {
            entity.HasQueryFilter(application => application.Applicant.AdminSuspendedAt == null
                && application.Applicant.AdminArchivedAt == null
                && application.Request.Owner.AdminSuspendedAt == null
                && application.Request.Owner.AdminArchivedAt == null);
            entity.HasKey(application => new { application.RequestId, application.ApplicantId });
            entity.HasOne(application => application.Request).WithMany(request => request.Applications)
                .HasForeignKey(application => application.RequestId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(application => application.Applicant).WithMany().HasForeignKey(application => application.ApplicantId)
                .OnDelete(DeleteBehavior.NoAction);
        });
        builder.Entity<IskoSession>(e =>
        {
            e.HasIndex(s => new { s.Closed, s.ApplyUntil });
        });
        builder.Entity<SessionAudition>(e =>
        {
            e.HasQueryFilter(a => a.Artist.AdminSuspendedAt == null && a.Artist.AdminArchivedAt == null);
            e.HasKey(a => new { a.SessionId, a.ArtistId });
            e.HasOne(a => a.Session).WithMany().HasForeignKey(a => a.SessionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(a => a.Artist).WithMany().HasForeignKey(a => a.ArtistId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(a => a.ArtistId);
        });

        builder.Entity<IdentityUserLogin<string>>(entity =>
        {
            entity.Property(login => login.LoginProvider).HasMaxLength(128);
            entity.Property(login => login.ProviderKey).HasMaxLength(128);
        });

        builder.Entity<IdentityUserToken<string>>(entity =>
        {
            entity.Property(token => token.LoginProvider).HasMaxLength(128);
            entity.Property(token => token.Name).HasMaxLength(128);
        });

        builder.Entity<ApplicationUser>()
            .HasQueryFilter(user => user.AdminSuspendedAt == null && user.AdminArchivedAt == null);

        builder.Entity<ApplicationUser>()
            .Property(u => u.PublicFields)
            // None is a real privacy choice. Only the initial field set may use the SQL default.
            .HasSentinel(ProfileField.FullName | ProfileField.College)
            .HasDefaultValue(ProfileField.FullName | ProfileField.College);

        builder.Entity<CampusPulseVote>(entity =>
        {
            entity.HasQueryFilter(vote => vote.User != null
                && vote.User.AdminSuspendedAt == null && vote.User.AdminArchivedAt == null);
            entity.HasKey(vote => vote.UserId);
            entity.Property(vote => vote.UserId).HasMaxLength(450);
            entity.Property(vote => vote.VibeCode).HasMaxLength(24).IsRequired();
            entity.HasIndex(vote => vote.ManilaDay);
            entity.HasOne(vote => vote.User).WithMany().HasForeignKey(vote => vote.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AdminAccountTransfer>(entity =>
        {
            entity.Property(transfer => transfer.SourceUserId).HasMaxLength(450);
            entity.Property(transfer => transfer.DestinationUserId).HasMaxLength(450);
            entity.Property(transfer => transfer.InitiatedByUserId).HasMaxLength(450);
            entity.Property(transfer => transfer.DetailsJson).HasColumnType("nvarchar(max)");
            entity.HasIndex(transfer => new { transfer.SourceUserId, transfer.CreatedAt });
            entity.HasIndex(transfer => new { transfer.DestinationUserId, transfer.CreatedAt });
        });

        builder.Entity<Track>(e =>
        {
            e.HasQueryFilter(track => track.AdminDeletedAt == null && track.ActiveTakedownReportId == null && track.OwnerDeletedAt == null
                && (track.ReleaseId == null || track.Release == null || track.Release.AdminDeletedAt == null)
                && track.Uploader != null
                && track.Uploader.AdminSuspendedAt == null
                && track.Uploader.AdminArchivedAt == null);
            e.Property(t => t.Visibility).HasDefaultValue(TrackVisibility.Public);
            e.Property(t => t.College).HasDefaultValue(Colleges.Other);
            e.Property(t => t.DurationSeconds).HasDefaultValue(0);
            e.Property(t => t.IsExplicit).HasDefaultValue(false);
            e.Property(t => t.RightsConfirmed).HasDefaultValue(false);

            e.HasIndex(t => new { t.Visibility, t.UploadedAt }).IsDescending(false, true);
            e.HasIndex(t => t.College);
            e.HasIndex(t => t.UploaderId);
            e.HasIndex(t => t.PlayCount).IsDescending();

            e.HasOne(t => t.Release)
                .WithMany(r => r.Tracks)
                .HasForeignKey(t => t.ReleaseId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<SongStoryChapter>(e =>
        {
            e.HasQueryFilter(item => item.Track.AdminDeletedAt == null && item.Track.ActiveTakedownReportId == null && item.Track.OwnerDeletedAt == null
                && item.Track.Uploader != null
                && item.Track.Uploader.AdminSuspendedAt == null
                && item.Track.Uploader.AdminArchivedAt == null
                && (item.Track.Release == null || item.Track.Release.AdminDeletedAt == null));
            e.HasOne(item => item.Track).WithMany().HasForeignKey(item => item.TrackId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(item => new { item.TrackId, item.StartSeconds }).IsUnique();
        });

        builder.Entity<Genre>(e =>
        {
            e.HasIndex(g => g.Name).IsUnique();
        });

        builder.Entity<TrackGenre>(e =>
        {
            e.HasQueryFilter(item => item.Track != null && item.Track.AdminDeletedAt == null && item.Track.ActiveTakedownReportId == null && item.Track.OwnerDeletedAt == null
                && item.Track.Uploader != null
                && item.Track.Uploader.AdminSuspendedAt == null
                && item.Track.Uploader.AdminArchivedAt == null
                && (item.Track.Release == null || item.Track.Release.AdminDeletedAt == null));
            e.HasKey(tg => new { tg.TrackId, tg.GenreId });
            e.HasOne(tg => tg.Track)
                .WithMany(t => t.TrackGenres)
                .HasForeignKey(tg => tg.TrackId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(tg => tg.Genre)
                .WithMany(g => g.TrackGenres)
                .HasForeignKey(tg => tg.GenreId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Release>(e =>
        {
            e.HasQueryFilter(release => release.AdminDeletedAt == null
                && release.Owner != null
                && release.Owner.AdminSuspendedAt == null
                && release.Owner.AdminArchivedAt == null);
            e.HasOne(r => r.Owner)
                .WithMany()
                .HasForeignKey(r => r.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Notification>(entity =>
        {
            entity.HasQueryFilter(notification => notification.User.AdminSuspendedAt == null
                && notification.User.AdminArchivedAt == null);
            entity.HasOne(notification => notification.User).WithMany()
                .HasForeignKey(notification => notification.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(notification => new { notification.UserId, notification.IsRead, notification.CreatedAt })
                .IsDescending(false, false, true);
        });

        builder.Entity<Follow>(entity =>
        {
            entity.HasKey(follow => new { follow.UserId, follow.ArtistProfileId });
            entity.HasOne(follow => follow.User).WithMany().HasForeignKey(follow => follow.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(follow => follow.ArtistProfile).WithMany().HasForeignKey(follow => follow.ArtistProfileId)
                .OnDelete(DeleteBehavior.NoAction);
            entity.HasQueryFilter(follow => follow.User.AdminArchivedAt == null && follow.User.AdminSuspendedAt == null
                && follow.ArtistProfile.Status == ArtistStatus.Approved
                && follow.ArtistProfile.User.AdminArchivedAt == null && follow.ArtistProfile.User.AdminSuspendedAt == null);
        });

        builder.Entity<ArtistProfile>(e =>
        {
            e.HasQueryFilter(profile => profile.User.AdminSuspendedAt == null
                && profile.User.AdminArchivedAt == null);
            e.Property(profile => profile.StageName)
                .UseCollation("Latin1_General_100_CI_AS");
            e.Property(profile => profile.ReviewNote).HasMaxLength(300);
            e.HasIndex(profile => profile.UserId).IsUnique();
            e.HasIndex(profile => profile.StageName).IsUnique();
            e.HasOne(profile => profile.User)
                .WithOne(user => user.ArtistProfile)
                .HasForeignKey<ArtistProfile>(profile => profile.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserSetting>(e =>
        {
            e.HasQueryFilter(s => s.User != null
                && s.User.AdminSuspendedAt == null && s.User.AdminArchivedAt == null);
            e.HasIndex(s => new { s.UserId, s.Key }).IsUnique();
            e.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserSocialLink>(e =>
        {
            e.HasQueryFilter(link => link.User != null
                && link.User.AdminSuspendedAt == null && link.User.AdminArchivedAt == null);
            e.Property(l => l.Platform).HasConversion<string>().HasMaxLength(20);
            e.HasOne(l => l.User).WithMany(u => u.SocialLinks).HasForeignKey(l => l.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Per-listener feeds seek by account, then read the newest rows first.
        builder.Entity<TrackLike>()
            .HasIndex(l => new { l.UserId, l.LikedAt, l.TrackId }).IsDescending(false, true, false);
        builder.Entity<TrackPlay>()
            .HasIndex(p => new { p.UserId, p.PlayedAt, p.TrackId }).IsDescending(false, true, false);

        // One like per user per track
        builder.Entity<TrackLike>()
            .HasQueryFilter(like => like.Track != null && like.Track.AdminDeletedAt == null && like.Track.ActiveTakedownReportId == null && like.Track.OwnerDeletedAt == null
                && like.Track.Uploader != null
                && like.Track.Uploader.AdminSuspendedAt == null
                && like.Track.Uploader.AdminArchivedAt == null
                && (like.Track.Release == null || like.Track.Release.AdminDeletedAt == null));

        builder.Entity<TrackLike>()
            .HasIndex(l => new { l.UserId, l.TrackId })
            .IsUnique();

        builder.Entity<TrackLike>()
            .HasOne(l => l.Track)
            .WithMany(t => t.Likes)
            .HasForeignKey(l => l.TrackId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<TrackLike>()
            .HasOne(l => l.User)
            .WithMany()
            .HasForeignKey(l => l.UserId)
            .OnDelete(DeleteBehavior.NoAction);

        // Track-first supports per-track history queries; date-first supports the weekly ranking range.
        builder.Entity<TrackPlay>()
            .HasQueryFilter(play => play.Track != null && play.Track.AdminDeletedAt == null && play.Track.ActiveTakedownReportId == null && play.Track.OwnerDeletedAt == null
                && play.Track.Uploader != null
                && play.Track.Uploader.AdminSuspendedAt == null
                && play.Track.Uploader.AdminArchivedAt == null
                && (play.Track.Release == null || play.Track.Release.AdminDeletedAt == null));

        builder.Entity<TrackPlay>()
            .HasIndex(p => new { p.TrackId, p.PlayedAt });

        builder.Entity<TrackPlay>()
            .HasIndex(p => new { p.PlayedAt, p.TrackId });

        builder.Entity<TrackPlay>()
            .HasOne(p => p.Track)
            .WithMany(t => t.Plays)
            .HasForeignKey(p => p.TrackId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<TrackPlay>()
            .HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.Entity<PlaylistTrack>()
            .HasQueryFilter(item => item.Playlist != null && item.Playlist.AdminDeletedAt == null
                && item.Playlist.Owner != null
                && item.Playlist.Owner.AdminSuspendedAt == null
                && item.Playlist.Owner.AdminArchivedAt == null
                && item.Track != null && item.Track.AdminDeletedAt == null && item.Track.ActiveTakedownReportId == null && item.Track.OwnerDeletedAt == null
                && item.Track.Uploader != null
                && item.Track.Uploader.AdminSuspendedAt == null
                && item.Track.Uploader.AdminArchivedAt == null
                && (item.Track.Release == null || item.Track.Release.AdminDeletedAt == null));

        builder.Entity<PlaylistTrack>()
            .HasKey(pt => new { pt.PlaylistId, pt.TrackId });

        builder.Entity<PlaylistTrack>()
            .HasOne(pt => pt.Playlist)
            .WithMany(p => p.PlaylistTracks)
            .HasForeignKey(pt => pt.PlaylistId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<PlaylistTrack>()
            .HasOne(pt => pt.Track)
            .WithMany(t => t.PlaylistTracks)
            .HasForeignKey(pt => pt.TrackId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict avoids SQL Server "multiple cascade paths" errors
        builder.Entity<Track>()
            .HasOne(t => t.Uploader)
            .WithMany()
            .HasForeignKey(t => t.UploaderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Playlist>()
            .HasQueryFilter(playlist => playlist.AdminDeletedAt == null
                && playlist.Owner != null
                && playlist.Owner.AdminSuspendedAt == null
                && playlist.Owner.AdminArchivedAt == null);

        builder.Entity<Playlist>()
            .HasOne(p => p.Owner)
            .WithMany()
            .HasForeignKey(p => p.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Folder>(e =>
        {
            e.HasQueryFilter(folder => folder.AdminDeletedAt == null
                && folder.Owner != null
                && folder.Owner.AdminSuspendedAt == null
                && folder.Owner.AdminArchivedAt == null);
            e.HasIndex(folder => folder.OwnerId);
            e.HasOne(folder => folder.Owner)
                .WithMany()
                .HasForeignKey(folder => folder.OwnerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<FolderItem>(entity =>
        {
            entity.HasQueryFilter(item => item.Folder != null && item.Folder.AdminDeletedAt == null
                && item.Folder.Owner != null
                && item.Folder.Owner.AdminSuspendedAt == null
                && item.Folder.Owner.AdminArchivedAt == null
                && (item.TrackId == null || (item.Track != null && item.Track.AdminDeletedAt == null && item.Track.ActiveTakedownReportId == null && item.Track.OwnerDeletedAt == null
                    && item.Track.Uploader != null
                    && item.Track.Uploader.AdminSuspendedAt == null
                    && item.Track.Uploader.AdminArchivedAt == null
                    && (item.Track.Release == null || item.Track.Release.AdminDeletedAt == null)))
                && (item.Playlist == null || (item.Playlist.AdminDeletedAt == null
                    && item.Playlist.Owner != null
                    && item.Playlist.Owner.AdminSuspendedAt == null
                    && item.Playlist.Owner.AdminArchivedAt == null))
                && (item.Release == null || (item.Release.AdminDeletedAt == null
                    && item.Release.Owner != null
                    && item.Release.Owner.AdminSuspendedAt == null
                    && item.Release.Owner.AdminArchivedAt == null)));
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_FolderItems_OneTarget",
                "([TrackId] IS NOT NULL AND [PlaylistId] IS NULL AND [ReleaseId] IS NULL) OR " +
                "([TrackId] IS NULL AND [PlaylistId] IS NOT NULL AND [ReleaseId] IS NULL) OR " +
                "([TrackId] IS NULL AND [PlaylistId] IS NULL AND [ReleaseId] IS NOT NULL)"));
            entity.HasIndex(item => new { item.FolderId, item.TrackId }).IsUnique().HasFilter("[TrackId] IS NOT NULL");
            entity.HasIndex(item => new { item.FolderId, item.PlaylistId }).IsUnique().HasFilter("[PlaylistId] IS NOT NULL");
            entity.HasIndex(item => new { item.FolderId, item.ReleaseId }).IsUnique().HasFilter("[ReleaseId] IS NOT NULL");
            entity.HasOne(item => item.Folder).WithMany(folder => folder.Items).HasForeignKey(item => item.FolderId)
                .OnDelete(DeleteBehavior.NoAction);
            entity.HasOne(item => item.Track).WithMany().HasForeignKey(item => item.TrackId)
                .OnDelete(DeleteBehavior.NoAction);
            entity.HasOne(item => item.Playlist).WithMany().HasForeignKey(item => item.PlaylistId)
                .OnDelete(DeleteBehavior.NoAction);
            entity.HasOne(item => item.Release).WithMany().HasForeignKey(item => item.ReleaseId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<LibrarySavedRelease>(entity =>
        {
            entity.HasQueryFilter(item => item.Release != null && item.Release.AdminDeletedAt == null
                && item.Release.Owner != null
                && item.Release.Owner.AdminSuspendedAt == null
                && item.Release.Owner.AdminArchivedAt == null);
            entity.HasKey(item => new { item.UserId, item.ReleaseId });
            entity.HasIndex(item => item.SavedAt);
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Release).WithMany().HasForeignKey(item => item.ReleaseId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<LibrarySavedArtist>(entity =>
        {
            entity.HasQueryFilter(item => item.ArtistProfile != null
                && item.ArtistProfile.User.AdminSuspendedAt == null
                && item.ArtistProfile.User.AdminArchivedAt == null);
            entity.HasKey(item => new { item.UserId, item.ArtistProfileId });
            entity.HasIndex(item => item.SavedAt);
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ArtistProfile).WithMany().HasForeignKey(item => item.ArtistProfileId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<ApplicationUser>().Property(u => u.DedicationCode).HasDefaultValueSql("NEWID()");
        builder.Entity<ApplicationUser>().HasIndex(u => u.DedicationCode).IsUnique();
        builder.Entity<DedicationPreference>(e =>
        {
            e.HasIndex(p => new { p.ViewerId, p.SenderId }).IsUnique();
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(p => p.ViewerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(p => p.SenderId).OnDelete(DeleteBehavior.NoAction);
        });
        builder.Entity<Dedication>(e =>
        {
            e.HasIndex(d => new { d.RecipientUserId, d.CreatedAt });
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(d => d.RecipientUserId).OnDelete(DeleteBehavior.NoAction);
            e.HasQueryFilter(dedication => dedication.OwnerDeletedAt == null && dedication.AdminDeletedAt == null
                && (dedication.FromUser == null
                    || (dedication.FromUser.AdminSuspendedAt == null && dedication.FromUser.AdminArchivedAt == null))
                && (dedication.TrackId == null
                    || (dedication.Track != null && dedication.Track.AdminDeletedAt == null && dedication.Track.ActiveTakedownReportId == null && dedication.Track.OwnerDeletedAt == null
                        && (dedication.Track.Release == null || dedication.Track.Release.AdminDeletedAt == null)
                        && dedication.Track.Uploader != null
                        && dedication.Track.Uploader.AdminSuspendedAt == null
                        && dedication.Track.Uploader.AdminArchivedAt == null)));
            e.HasIndex(d => new { d.FromUserId, d.CreatedAt });

            e.HasOne(d => d.Track)
                .WithMany(t => t.Dedications)
                .HasForeignKey(d => d.TrackId)
                .OnDelete(DeleteBehavior.NoAction);

            e.HasOne(d => d.FromUser)
                .WithMany()
                .HasForeignKey(d => d.FromUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<DedicationCapsule>(entity =>
        {
            entity.HasQueryFilter(c => c.Owner.AdminSuspendedAt == null && c.Owner.AdminArchivedAt == null);
            entity.HasOne(c => c.Owner).WithMany().HasForeignKey(c => c.OwnerId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(c => new { c.OwnerId, c.UnlockOnManila, c.Id });
        });

        builder.Entity<DedicationReport>(e =>
        {
            e.HasQueryFilter(report => report.Dedication != null && report.Dedication.AdminDeletedAt == null);
            e.Property(r => r.Status).HasDefaultValue(ModerationReportStatus.Open);
            e.HasOne(r => r.Dedication)
                .WithMany()
                .HasForeignKey(r => r.DedicationId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(r => r.Reporter)
                .WithMany()
                .HasForeignKey(r => r.ReporterUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<TakedownReport>(e =>
        {
            e.Property(r => r.Status).HasDefaultValue(ModerationReportStatus.Open);
            e.HasIndex(r => r.CreatedAt);
            e.HasOne(r => r.Track)
                .WithMany()
                .HasForeignKey(r => r.TrackId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(r => r.Reporter)
                .WithMany()
                .HasForeignKey(r => r.ReporterUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }
}

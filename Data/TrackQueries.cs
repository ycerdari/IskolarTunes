using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Data;

public static class TrackQueries
{
    // Pass the signed-in listener's preference. Omit it only where no listener is involved
    // (Studio stats, notification fan-out).
    public static IQueryable<Track> PublicTracks(this IQueryable<Track> tracks, bool allowExplicit = true)
    {
        var query = tracks.Where(track => track.AdminDeletedAt == null && track.OwnerDeletedAt == null && track.ActiveTakedownReportId == null
            && track.Visibility == TrackVisibility.Public
            && (track.ReleaseId == null || (track.Release != null && track.Release.AdminDeletedAt == null))
            && track.Uploader != null
            && track.Uploader.AdminSuspendedAt == null
            && track.Uploader.AdminArchivedAt == null
            && track.Uploader.ArtistProfile != null
            && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved);
        return allowExplicit ? query : query.Where(track => !track.IsExplicit);
    }

    // Older uploads can have only a text genre. Keep them discoverable without rewriting metadata.
    public static IQueryable<Track> InGenre(this IQueryable<Track> tracks, string genre) =>
        tracks.Where(t => t.Genre == genre || t.TrackGenres.Any(g => g.Genre.Name == genre || g.CustomName == genre));

    public static IQueryable<TrackReadModel> ForDisplay(this IQueryable<Track> tracks, string? viewerId, bool details = false) =>
        tracks.AsNoTracking().Select(t => new TrackReadModel
        {
            Id = t.Id, Title = t.Title, UploaderId = t.UploaderId,
            ArtistName = t.Uploader!.ArtistProfile!.StageName, Genre = t.Genre, College = t.College,
            DurationSeconds = t.DurationSeconds, UploadedAt = t.UploadedAt, Visibility = t.Visibility,
            HasCover = t.CoverImagePath != null && t.CoverImagePath != "",
            IsExplicit = t.IsExplicit, FeaturedArtists = details ? t.FeaturedArtists : null,
            Description = details ? t.Description : null,
            Release = details && t.Release != null ? new TrackRelease(t.Release.Id, t.Release.OwnerId,
                t.Release.Title, t.Release.ReleaseType, t.Release.CustomTypeName) : null,
            LikeCount = details ? t.Likes.Count() : 0, LikedByMe = details && t.Likes.Any(l => l.UserId == viewerId)
        });

    // Public or unlisted. An artist can always open their own explicit songs.
    public static IQueryable<Track> ViewableTracks(
        this IQueryable<Track> tracks, bool allowExplicit = true, string? viewerId = null)
    {
        var query = tracks.Where(track => (track.Visibility == TrackVisibility.Public
                || track.Visibility == TrackVisibility.Unlisted)
            && track.AdminDeletedAt == null && track.OwnerDeletedAt == null && track.ActiveTakedownReportId == null
            && track.Uploader != null
            && track.Uploader.AdminSuspendedAt == null
            && track.Uploader.AdminArchivedAt == null
            && track.Uploader.ArtistProfile != null
            && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved);
        return allowExplicit ? query : query.Where(track => !track.IsExplicit || track.UploaderId == viewerId);
    }

    // Shared by Recents and the profile.

    public static IQueryable<RecentPlayRecord> RecentPlaysForUser(
        this ApplicationDbContext db,
        string userId,
        bool allowExplicit = true)
    {
        var eligible = db.Tracks.AsNoTracking()
            .PublicTracks(allowExplicit);

        return db.TrackPlays.AsNoTracking()
            .Where(play => play.UserId == userId
                && eligible.Any(track => track.Id == play.TrackId))
            .GroupBy(play => play.TrackId)
            .Select(group => new
            {
                TrackId = group.Key,
                PlayedAt = group.Max(play => play.PlayedAt)
            })
            .OrderByDescending(record => record.PlayedAt)
            .ThenBy(record => record.TrackId)
            .Select(record => new RecentPlayRecord(
                record.TrackId,
                record.PlayedAt));
    }

}

public sealed record RecentPlayRecord(int TrackId, DateTime PlayedAt);
using IskolarTunes.Models;

namespace IskolarTunes.Data;

public static class TrackQueries
{
    public static IQueryable<Track> PublicTracks(this IQueryable<Track> tracks) =>
        tracks.Where(track => track.AdminDeletedAt == null
            && track.Visibility == TrackVisibility.Public
            && (track.ReleaseId == null || (track.Release != null && track.Release.AdminDeletedAt == null))
            && track.Uploader != null
            && track.Uploader.AdminSuspendedAt == null
            && track.Uploader.AdminArchivedAt == null
            && track.Uploader.ArtistProfile != null
            && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved);

    public static IQueryable<Track> ViewableTracks(this IQueryable<Track> tracks) =>
    tracks.Where(track => (track.Visibility == TrackVisibility.Public || track.Visibility == TrackVisibility.Unlisted)
        && track.Uploader != null
        && track.Uploader.ArtistProfile != null
        && track.Uploader.ArtistProfile.Status == ArtistStatus.Approved);
}

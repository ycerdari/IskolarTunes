using IskolarTunes.Data;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

// Use the same visibility rules and jacket on discographies, release pages and related cards.
internal static class ReleaseCatalog
{
    internal static IQueryable<Release> ForArtist(ApplicationDbContext db, IQueryable<Track> visible, string ownerId) =>
        db.Releases.AsNoTracking().Where(r => r.OwnerId == ownerId &&
            visible.Any(t => t.UploaderId == ownerId && t.ReleaseId == r.Id));

    internal static IQueryable<ArtistReleaseViewModel> Sleeves(this IQueryable<Release> releases, IQueryable<Track> visible) =>
        releases.Select(r => new ArtistReleaseViewModel(r.Id, r.Title, r.Year,
            visible.Where(t => t.UploaderId == r.OwnerId && t.ReleaseId == r.Id && t.CoverImagePath != null)
                .OrderBy(t => t.Id).Select(t => (int?)t.Id).FirstOrDefault(),
            r.ReleaseType, r.CustomTypeName));

    internal static IOrderedQueryable<Release> NewestFirst(this IQueryable<Release> releases) =>
        releases.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);
}

using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed class ListenerProfileService(
    ApplicationDbContext db, UserSettingsService settings, FollowService follows)
{
    private const int FollowingPageSize = 60;
    private const int TileLimit = 60;
    private const int RecentLimit = 10;

    public Task<bool> IsApprovedArtistAsync(string userId, CancellationToken ct = default) =>
        db.ArtistProfiles.AsNoTracking()
            .AnyAsync(p => p.UserId == userId && p.Status == ArtistStatus.Approved, ct);

    public async Task<ListenerProfileViewModel?> GetAsync(
        string targetId, string viewerId, int followingPage = 1, CancellationToken ct = default)
    {
        var isOwner = string.Equals(targetId, viewerId, StringComparison.Ordinal);

        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == targetId
                && (isOwner || (u.AdminSuspendedAt == null && u.AdminArchivedAt == null)))
            .Select(u => new { u.FullName, u.College, u.PublicFields })
            .SingleOrDefaultAsync(ct);
        if (user == null) return null;

        // Others only see the name and college the user made public.

        var prefs = await db.UserSettings.AsNoTracking()
            .Where(s => s.UserId == targetId
                && (s.Key == "vis"
                    || s.Key == "favpub"
                    || s.Key == "actv"
                    || s.Key == "priv"))
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);

        bool On(string key, bool fallback) =>
            prefs.TryGetValue(key, out var v) ? v == "1" : fallback;

        var isPrivate = !isOwner && On("vis", false);

        var fullName = string.IsNullOrWhiteSpace(user.FullName)
            ? null
            : user.FullName.Trim();

        var displayName = !isPrivate
            && (isOwner || user.PublicFields.HasFlag(ProfileField.FullName))
            && fullName != null
                ? fullName
                : "Listener";

        var vm = new ListenerProfileViewModel
        {
            UserId = targetId,
            DisplayName = displayName,
            Initial = char.ToUpperInvariant(displayName[0]).ToString(),

            College = !isPrivate
                && (isOwner || user.PublicFields.HasFlag(ProfileField.College))
                    ? user.College
                    : null,

            IsOwner = isOwner,
            IsPrivate = isPrivate
        };

        if (vm.IsPrivate) return vm;

        var allowExplicit = await settings.AllowsExplicitAsync(viewerId, ct);
        var eligible = db.Tracks.AsNoTracking().PublicTracks(allowExplicit);

        // ---- Public playlists (+ Liked songs when favpub is on)
        var tiles = new List<ProfileTileViewModel>();
        if (On("favpub", false))
        {
            var liked = eligible.Where(t => t.Likes.Any(l => l.UserId == targetId));
            var likedCount = await liked.CountAsync(ct);
            var likedCover = await liked.Where(t => t.CoverImagePath != null)
                .OrderByDescending(t => t.Likes.Where(l => l.UserId == targetId)
                    .Select(l => (DateTime?)l.LikedAt).Max())
                .Select(t => (int?)t.Id).FirstOrDefaultAsync(ct);
            tiles.Add(new ProfileTileViewModel("liked", null, "Liked songs", likedCount, 0, likedCover));
        }

        var playlists = await db.Playlists.AsNoTracking()
            .Where(p => p.OwnerId == targetId && p.IsPublic)
            .OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
            .Take(TileLimit)
            .Select(p => new
            {
                p.Id,
                p.Name,
                Count = db.PlaylistTracks.Count(pt => pt.PlaylistId == p.Id
                    && eligible.Any(t => t.Id == pt.TrackId)),
                Cover = db.PlaylistTracks
                    .Where(pt => pt.PlaylistId == p.Id
                        && eligible.Any(t => t.Id == pt.TrackId && t.CoverImagePath != null))
                    .OrderBy(pt => pt.Position)
                    .Select(pt => (int?)pt.TrackId).FirstOrDefault()
            })
            .ToListAsync(ct);
        tiles.AddRange(playlists.Select(p =>
            new ProfileTileViewModel("playlist", p.Id, p.Name, p.Count, p.Id, p.Cover)));
        vm.Tiles = tiles;
        vm.PublicPlaylistCount = await db.Playlists.AsNoTracking()
            .CountAsync(p => p.OwnerId == targetId && p.IsPublic, ct);

        // ---- Following
        var followed = follows.Following(targetId)
            .Where(f => f.ArtistProfile.Status == ArtistStatus.Approved);
        var followingCount = await followed.CountAsync(ct);
        var lastPage = followingCount == 0 ? 1 : (followingCount - 1) / FollowingPageSize + 1;
        var page = Math.Clamp(followingPage, 1, lastPage);
        vm.Following = await followed
            .OrderBy(f => f.ArtistProfile.StageName).ThenBy(f => f.ArtistProfileId)
            .Skip((page - 1) * FollowingPageSize).Take(FollowingPageSize)
            .Select(f => new FollowedArtistLink(f.ArtistProfile.UserId, f.ArtistProfile.StageName))
            .ToListAsync(ct);
        vm.FollowingCount = followingCount;
        vm.FollowingPage = page;
        vm.HasNextFollowingPage = page < lastPage;

        // ---- Recently played: owner always; others only when actv is on and priv is off
        if (isOwner || (On("actv", true) && !On("priv", false)))
        {
            vm.ShowRecent = true;
            var plays = await db.RecentPlaysForUser(targetId, allowExplicit)
                .Take(RecentLimit).ToListAsync(ct);
            var ids = plays.Select(p => p.TrackId).ToArray();
            var details = await eligible.Where(t => ids.Contains(t.Id))
                .Select(t => new ProfileRecentTrackViewModel
                {
                    TrackId = t.Id,
                    Title = t.Title,
                    ArtistName = t.Uploader!.ArtistProfile!.StageName,
                    College = t.College,
                    Genre = t.Genre,
                    DurationSeconds = t.DurationSeconds,
                    HasCover = t.CoverImagePath != null
                })
                .ToDictionaryAsync(t => t.TrackId, ct);
            vm.Recent = plays.Where(p => details.ContainsKey(p.TrackId))
                .Select(p => { var d = details[p.TrackId]; d.PlayedAt = p.PlayedAt; return d; })
                .ToList();
        }

        return vm;
    }
}
namespace IskolarTunes.ViewModels;

public sealed record FollowedArtistLink(string UserId, string StageName);
public sealed record FollowingProfileViewModel(
    string DisplayName, int FollowingCount, IReadOnlyList<FollowedArtistLink> Artists, int Page, bool HasNextPage);

namespace IskolarTunes.ViewModels;

public sealed record CatalogueFacet(string Name, string Value, int SongCount);
public sealed record CatalogueArtist(string UserId, string Name, string? College, int SongCount);

public sealed class CatalogueViewModel
{
    public int NewThisWeek { get; init; }
    public int PlayedSongs { get; init; }
    public int PublicSongCount { get; init; }
    public int DedicatedSongCount { get; init; }
    public int LikedSongCount { get; init; }
    public IReadOnlyList<CatalogueFacet> Genres { get; init; } = [];
    public IReadOnlyList<CatalogueFacet> ReleaseTypes { get; init; } = [];
    public IReadOnlyList<CatalogueFacet> Colleges { get; init; } = [];
    public IReadOnlyList<CatalogueArtist> Artists { get; init; } = [];
    public int ArtistPage { get; init; }
    public int ArtistPageCount { get; init; }
}

namespace IskolarTunes.ViewModels;

public class HomeTrackViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ArtistId { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;
    public string? College { get; set; }
    public string? Genre { get; set; }
    public bool HasCover { get; set; }
    public int DurationSeconds { get; set; }
    public int WeeklyPlays { get; set; }
    public int LikeCount { get; set; }
    public bool LikedByMe { get; set; }
}

public class HomeGenreViewModel
{
    public string Name { get; set; } = string.Empty;
    public int Count { get; set; }
}

public sealed class HomeCollectionCard
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public int? CoverTrackId { get; init; }
    public int SongCount { get; init; }
    public string? ArtistId { get; init; }
    public string? Artist { get; init; }
    public string? College { get; init; }
    public ReleaseType? Type { get; init; }
    public string? CustomType { get; init; }
    public bool IsStandalone { get; init; }
    public HomeTrackViewModel? Track { get; set; }
}

public class HomeViewModel
{
    public List<HomeTrackViewModel> Recent { get; set; } = [];
    public List<HomeTrackViewModel> Latest { get; set; } = new();     // newest overall
    public List<HomeTrackViewModel> Shelf { get; set; } = new();      // newest matching the selected genre
    public List<HomeTrackViewModel> Trending { get; set; } = new();
    public List<HomeGenreViewModel> Genres { get; set; } = new();

    public List<HomeCollectionCard> CollegeCatalogue { get; set; } = [];
    public List<HomeCollectionCard> NewAlbums { get; set; } = [];
    public List<HomeCollectionCard> NewSingles { get; set; } = [];
    public List<HomeCollectionCard> PlaylistsForYou { get; set; } = [];
    public List<(HomeTrackViewModel Track, string Activity)> MusicForYou { get; set; } = [];

    public string? College { get; set; }
    public string? Genre { get; set; }

    public bool FairRotationEnabled { get; set; }

    public bool Filtered => Genre != null;
    public string ShelfTitle => Filtered ? $"{Genre} songs" : "New from PUP artists";

    public HomeTrackViewModel? Spotlight { get; set; }

    // Everything the player can play, without duplicates
    public List<HomeTrackViewModel> Queue =>
        Latest.Concat(Trending).Concat(Shelf).Concat(Recent)
            .Concat(MusicForYou.Select(p => p.Track))
            .Concat(CollegeCatalogue.Concat(NewSingles).Select(c => c.Track))
            .Append(Spotlight).OfType<HomeTrackViewModel>()
            .DistinctBy(t => t.Id).ToList();
}
namespace IskolarTunes.Services;

public static class GenreArtwork
{
    // Keep each genre on the same panel of the eight-image contact sheet as rankings change.
    public static int Index(string name)
    {
        var key = name.Trim().ToLowerInvariant();
        return key switch
        {
            "acoustic" => 0, "alternative" or "rock" => 1, "ambient" => 2, "chillout" => 3,
            "electronic" => 4, "folk" => 5, "indie" => 6, "instrumental" or "classical" => 7,
            _ => key.Aggregate(0, (hash, ch) => (hash * 31 + ch) % 8)
        };
    }
}

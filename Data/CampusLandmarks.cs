namespace IskolarTunes.Data;

public sealed record CampusLandmark(string Code, string Name, string Caption);

// Curated thematic stops, not a navigation map or GPS coordinates.
public static class CampusLandmarks
{
    public static IReadOnlyList<CampusLandmark> All { get; } = Array.AsReadOnly(new[]
    {
        new CampusLandmark("main-building", "Main Building", "First days, familiar corridors and new beginnings."),
        new CampusLandmark("freedom-park", "Freedom Park", "Voices, gatherings and shared stories."),
        new CampusLandmark("lagoon", "Lagoon", "Quiet moments and conversations between classes."),
        new CampusLandmark("oval", "Oval", "Movement, energy and the rhythm of campus life."),
        new CampusLandmark("linear-park", "Linear Park", "Walks, reflections and the journey home.")
    });

    public static CampusLandmark? Find(string? code) =>
        All.FirstOrDefault(stop => string.Equals(stop.Code, code, StringComparison.Ordinal));
}

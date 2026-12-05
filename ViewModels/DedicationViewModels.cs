namespace IskolarTunes.ViewModels;

public class DedicationNoteViewModel
{
    public int Id { get; set; }
    public string ToName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string FromDisplay { get; set; } = string.Empty;
    public string TrackTitle { get; set; } = string.Empty;
    public double RotationDeg { get; set; }
}

public class DedicationDetailsViewModel
{
    public int Id { get; set; }
    public string ToName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string FromDisplay { get; set; } = string.Empty;
    public int TrackId { get; set; }
    public string TrackTitle { get; set; } = string.Empty;
    public string? College { get; set; }
    public int DurationSeconds { get; set; }
    public string TrackArtist { get; set; } = string.Empty;
}

public class DedicationTrackOption
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ArtistName { get; set; } = string.Empty;
}

public class DedicationComposeViewModel
{
    public List<DedicationTrackOption> Tracks { get; set; } = new();
    public bool AnonymousByDefault { get; set; }
}

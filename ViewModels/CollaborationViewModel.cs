namespace IskolarTunes.ViewModels;

public sealed class CollaborationViewModel
{
    public bool IsApprovedArtist { get; init; }
    public bool IsAdmin { get; init; }
    public string? Role { get; init; }
    public string? Genre { get; init; }
    public List<CollaborationRequest> Board { get; init; } = new();
    public List<CollaborationRequest> Mine { get; init; } = new();
    public List<CollaborationApplication> Applications { get; init; } = new();
    public List<CollaborationRequest> Review { get; init; } = new();
    public HashSet<int> AppliedIds { get; init; } = new();
}

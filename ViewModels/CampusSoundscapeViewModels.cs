using System.ComponentModel.DataAnnotations;
using IskolarTunes.Data;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace IskolarTunes.ViewModels;

public sealed class CampusStoryForm
{
    [StringLength(32)]
    public string? LandmarkCode { get; set; }

    [StringLength(500)]
    public string? Story { get; set; }

    public void NormalizeAndValidate(ModelStateDictionary state)
    {
        LandmarkCode = string.IsNullOrWhiteSpace(LandmarkCode) ? null : LandmarkCode.Trim();
        Story = string.IsNullOrWhiteSpace(Story) ? null : Story.Trim();
        if (LandmarkCode == null)
        {
            // An empty selection explicitly removes both fields.
            Story = null;
            return;
        }
        if (CampusLandmarks.Find(LandmarkCode) == null)
            state.AddModelError(nameof(LandmarkCode), "Choose a listed campus landmark.");
        if (Story == null)
            state.AddModelError(nameof(Story), "Tell listeners how this place inspired your song.");
        else if (Story.Length > 500)
            state.AddModelError(nameof(Story), "Use 500 characters or fewer.");
    }
}

public sealed record CampusStopViewModel(CampusLandmark Landmark, int TrackCount);

public sealed class CampusSoundscapeViewModel
{
    public required IReadOnlyList<CampusStopViewModel> Stops { get; init; }
    public required CampusLandmark Selected { get; init; }
    public required IReadOnlyList<Track> Tracks { get; init; }
    public int Page { get; init; }
    public int PageCount { get; init; }
}

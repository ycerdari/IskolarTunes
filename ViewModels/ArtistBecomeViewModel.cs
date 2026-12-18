using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.ViewModels;

public class ArtistBecomeViewModel : IskolarTunes.ViewModels.ArtistEvidence
{
    [Required, StringLength(60)]
    public string StageName { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string College { get; set; } = string.Empty;

    [StringLength(100)]
    public string? CollegeOther { get; set; }
}

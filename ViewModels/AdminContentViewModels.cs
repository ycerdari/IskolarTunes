using System.ComponentModel.DataAnnotations;
using IskolarTunes.Models;

namespace IskolarTunes.ViewModels;

public sealed class AdminContentPageViewModel
{
    public string Type { get; set; } = "tracks";
    public string? Search { get; set; }
    public int PageNumber { get; init; }
    public bool HasMore { get; init; }
    public bool IncludeDeleted { get; set; }
    public IReadOnlyList<AdminContentRowViewModel> Items { get; set; } = [];
}

public sealed class AdminContentRowViewModel
{
    public string Type { get; set; } = string.Empty;
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Owner { get; set; } = string.Empty;
    public bool TakenDown { get; init; }
    public bool IsDeleted { get; set; }
    public TrackVisibility? Visibility { get; set; }
    public ReleaseType? ReleaseType { get; set; }
    public int? Year { get; set; }
    public bool? IsPublic { get; set; }
    public bool? IsHidden { get; set; }
    public bool? IsAnonymous { get; set; }
    public string? FromName { get; set; }
    public string? ToName { get; set; }
    public string? Genre { get; set; }
    public string? FeaturedArtists { get; set; }
    public string? CustomTypeName { get; set; }
}

public sealed class AdminContentEditViewModel
{
    [StringLength(300)] public string? AuditReason { get; set; }

    [Required]
    public string Type { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int Id { get; set; }

    [StringLength(150)]
    public string? Title { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(100)]
    public string? Genre { get; set; }

    [StringLength(80)]
    public string? FeaturedArtists { get; set; }

    public TrackVisibility? Visibility { get; set; }
    public ReleaseType? ReleaseType { get; set; }
    public int? Year { get; set; }

    [StringLength(40)]
    public string? CustomTypeName { get; set; }

    public bool? IsPublic { get; set; }
    public bool? IsHidden { get; set; }
    public bool? IsAnonymous { get; set; }

    [StringLength(40)]
    public string? FromName { get; set; }

    [StringLength(40)]
    public string? ToName { get; set; }

    [StringLength(140)]
    public string? Message { get; set; }
}

public sealed class AdminAccountTransferViewModel
{
    [Required] public string Confirmation { get; set; } = string.Empty;
    [StringLength(300)] public string? AuditReason { get; set; }

    [Required]
    public string SourceUserId { get; set; } = string.Empty;

    [Required]
    public string DestinationUserId { get; set; } = string.Empty;

    [StringLength(60)]
    public string? NewArtistStageName { get; set; }
}

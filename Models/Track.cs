using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

public class Track
{
    public int Id { get; set; }

    [Required, StringLength(150)]
    public string Title { get; set; } = string.Empty;

    [StringLength(100)]
    public string? Genre { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(32)]
    public string? CampusLandmarkCode { get; set; }

    [StringLength(500)]
    public string? CampusStory { get; set; }

    public int? ReleaseId { get; set; }
    public Release? Release { get; set; }

    [StringLength(80)]
    public string? FeaturedArtists { get; set; }

    [Required, StringLength(10)]
    public string College { get; set; } = Colleges.Other;

    public TrackVisibility Visibility { get; set; } = TrackVisibility.Public;
    [ConcurrencyCheck] public int? ActiveTakedownReportId { get; set; }
    [ConcurrencyCheck] public DateTime? OwnerDeletedAt { get; set; }
    [ConcurrencyCheck] public DateTime? AdminDeletedAt { get; set; }
    public bool IsExplicit { get; set; }
    public int DurationSeconds { get; set; }

    [Required, StringLength(20)]
    public string FileFormat { get; set; } = string.Empty;

    [StringLength(255)]
    public string? OriginalFileName { get; set; }

    public bool RightsConfirmed { get; set; }
    public DateTime? RightsConfirmedAt { get; set; }
    public DateTime? FirstPublishedAt { get; set; }

    [Required]
    public string AudioFilePath { get; set; } = string.Empty;

    public string? CoverImagePath { get; set; }

    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    [Required, ConcurrencyCheck]
    public string UploaderId { get; set; } = string.Empty;
    public ApplicationUser? Uploader { get; set; }

    public ICollection<PlaylistTrack> PlaylistTracks { get; set; } = new List<PlaylistTrack>();
    public ICollection<TrackGenre> TrackGenres { get; set; } = new List<TrackGenre>();

    public int PlayCount { get; set; } = 0;

    public ICollection<TrackLike> Likes { get; set; } = new List<TrackLike>();
    public ICollection<TrackPlay> Plays { get; set; } = new List<TrackPlay>();
    public ICollection<Dedication> Dedications { get; set; } = new List<Dedication>();
}
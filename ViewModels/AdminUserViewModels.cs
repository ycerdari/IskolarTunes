using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.ViewModels;

public sealed class AdminUsersViewModel
{
    public string? Search { get; set; }
    public string? Status { get; init; }
    public string? Role { get; init; }
    public string? SourceSearch { get; init; }
    public string? DestinationSearch { get; init; }
    public int PageNumber { get; init; }
    public int SourcePage { get; init; }
    public int DestinationPage { get; init; }
    public bool HasMore { get; init; }
    public bool MoreSources { get; init; }
    public bool MoreDestinations { get; init; }
    public IReadOnlyList<AdminUserRowViewModel> Users { get; set; } = [];
    public IReadOnlyList<AdminUserChoiceViewModel> TransferAccounts { get; set; } = [];
}

public sealed class AdminUserChoiceViewModel
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool IsArchived { get; set; }
    public bool IsActive { get; set; }
}

public sealed class AdminUserRowViewModel
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Roles { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public bool IsListener { get; set; }
    public bool IsArtist { get; set; }
    public string? StageName { get; set; }
    public bool IsSuspended { get; set; }
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class AdminUserUpdateViewModel
{
    [StringLength(300)] public string? AuditReason { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    public bool IsListener { get; set; }
    public bool IsArtist { get; set; }
    public bool IsSuspended { get; set; }
    public bool IsArchived { get; set; }

    [StringLength(60)]
    public string? StageName { get; set; }

    public string? Search { get; set; }
}

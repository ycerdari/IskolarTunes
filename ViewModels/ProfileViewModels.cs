using System.ComponentModel.DataAnnotations;
using IskolarTunes.Models;

namespace IskolarTunes.ViewModels;

public class LinkInput
{
    public string Platform { get; set; } = string.Empty;

    [StringLength(30, ErrorMessage = "Use at most 30 characters.")]
    public string? Label { get; set; }

    [Required(ErrorMessage = "Enter a value."), StringLength(300, ErrorMessage = "Use at most 300 characters.")]
    public string Value { get; set; } = string.Empty;

    public bool IsPublic { get; set; }
}

public class ProfileInput
{
    [Required(ErrorMessage = "Enter your full name.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Use 2 to 100 characters.")]
    public string FullName { get; set; } = string.Empty;

    public string? College { get; set; }

    [StringLength(80, ErrorMessage = "Use at most 80 characters.")]
    public string? Program { get; set; }

    public DateOnly? Birthdate { get; set; }

    [StringLength(500, ErrorMessage = "Use at most {1} characters.")] 
    public string? Bio { get; set; }

    [StringLength(80, ErrorMessage = "Use at most 80 characters.")]
    public string? Location { get; set; }

    [StringLength(200, ErrorMessage = "Use at most 200 characters.")]
    public string? Website { get; set; }

    [StringLength(30, ErrorMessage = "Use at most 30 characters.")]
    public string? Pronouns { get; set; }

    [Phone(ErrorMessage = "Enter a valid phone number."), StringLength(30, ErrorMessage = "Use at most 30 characters.")]
    public string? PhoneNumber { get; set; }

    // Names of ProfileField values the user marked Public
    public List<string> PublicFields { get; set; } = new();

    public List<LinkInput> Links { get; set; } = new();
}

public class ProfileEditViewModel
{
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }

    public string FullName { get; set; } = string.Empty;
    public string? College { get; set; }
    public string? Program { get; set; }
    public DateOnly? Birthdate { get; set; }
    public string? Bio { get; set; }
    public string? Location { get; set; }
    public string? Website { get; set; }
    public string? Pronouns { get; set; }

    public ProfileField PublicFields { get; set; }
    public List<UserSocialLink> Links { get; set; } = new();
}
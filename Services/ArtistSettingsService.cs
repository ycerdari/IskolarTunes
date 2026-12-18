using System.Text.Json;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record ArtistSettingsSaveResult(IReadOnlyList<FieldError> Errors, string? PreviousPhotoPath)
{
    public bool Succeeded => Errors.Count == 0;
}

public class ArtistSettingsService
{
    private const int MaxLinks = 5;
    private readonly ApplicationDbContext _db;

    public ArtistSettingsService(ApplicationDbContext db) => _db = db;

    public async Task<ArtistSettingsProfileViewModel?> LoadProfileAsync(string userId)
    {
        var artist = await _db.ArtistProfiles.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == userId);
        if (artist == null) return null;
        return new ArtistSettingsProfileViewModel
        {
            StageName = artist.StageName,
            College = artist.College,
            Bio = artist.Bio,
            PickReleaseId = artist.PickReleaseId,
            ProfilePhotoPath = artist.ProfilePhotoPath,
            Links = ReadLinks(artist.LinksJson)
        };
    }

    internal static List<ArtistSettingsLinkViewModel> ReadLinks(string? json) =>
        json == null ? [] : JsonSerializer.Deserialize<List<ArtistSettingsLinkViewModel>>(json) ?? [];

    public async Task<ArtistSettingsSaveResult> SaveProfileAsync(
        string userId,
        ArtistSettingsUpdateInput input,
        string? newPhotoPath,
        bool removePhoto)
    {
        var errors = new List<FieldError>();
        var stageName = input.StageName?.Trim() ?? string.Empty;
        var college = Clean(input.College);
        var bio = Clean(input.Bio);

        if (stageName.Length is < 2 or > 60)
            errors.Add(new FieldError("Profile.StageName", "Use 2 to 60 characters for your stage name."));
        else if (await _db.ArtistProfiles.AnyAsync(profile =>
                     profile.UserId != userId && profile.StageName == stageName))
            errors.Add(new FieldError("Profile.StageName", "That stage name is taken."));

        if (college?.Length > 100)
            errors.Add(new FieldError("Profile.College", "Use at most 100 characters."));
        if (bio?.Length > 500)
            errors.Add(new FieldError("Profile.Bio", "Use at most 500 characters."));

        if (input.PickReleaseId is int pick &&
            !await _db.Releases.AnyAsync(r => r.Id == pick && r.OwnerId == userId))
            errors.Add(new FieldError("Profile.PickReleaseId", "Choose one of your own releases."));

        var links = ValidateLinks(input.Links, errors);
        if (errors.Count > 0) return new ArtistSettingsSaveResult(errors, null);

        var artist = await _db.ArtistProfiles
            .SingleOrDefaultAsync(profile => profile.UserId == userId);
        if (artist == null)
            return new ArtistSettingsSaveResult([new FieldError(string.Empty, "Artist account not found.")], null);

        var previousPhotoPath = artist.ProfilePhotoPath;
        if (artist.Status == ArtistStatus.Pending && artist.StageName != stageName && artist.SubmissionId != null)
            artist.SubmissionId = Guid.NewGuid();
        artist.StageName = stageName;
        if (newPhotoPath != null) artist.ProfilePhotoPath = newPhotoPath;
        else if (removePhoto) artist.ProfilePhotoPath = null;
        artist.College = college;
        artist.Bio = bio;
        artist.PickReleaseId = input.PickReleaseId;
        artist.LinksJson = JsonSerializer.Serialize(links);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ArtistSettingsSaveResult(
                [new FieldError(string.Empty, "Your application changed. Reload your profile and try again.")], null);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            if (await _db.ArtistProfiles.AsNoTracking()
                    .AnyAsync(profile => profile.UserId != userId && profile.StageName == stageName))
            {
                return new ArtistSettingsSaveResult(
                    [new FieldError("Profile.StageName", "That stage name is taken.")], null);
            }

            throw;
        }

        return new ArtistSettingsSaveResult([], previousPhotoPath);
    }

    private static List<ArtistSettingsLinkViewModel> ValidateLinks(
        List<LinkInput>? input,
        List<FieldError> errors)
    {
        var links = new List<ArtistSettingsLinkViewModel>();
        if (input == null)
        {
            errors.Add(new FieldError("Profile.Links", "The links list is required."));
            return links;
        }

        if (input.Count > MaxLinks)
        {
            errors.Add(new FieldError("Profile.Links", $"You can add up to {MaxLinks} links."));
            return links;
        }

        var seen = new HashSet<SocialPlatform>();
        var otherCount = 0;
        for (var index = 0; index < input.Count; index++)
        {
            var link = input[index];
            if (link == null)
            {
                errors.Add(new FieldError($"Profile.Links[{index}]", "The link entry is required."));
                continue;
            }

            if (!Enum.TryParse<SocialPlatform>(link.Platform, true, out var platform)
                || !Enum.IsDefined(platform))
            {
                errors.Add(new FieldError($"Profile.Links[{index}].Platform", "Choose a valid platform."));
                continue;
            }

            if (platform == SocialPlatform.Other)
            {
                if (++otherCount > SocialLinkRules.MaxOtherLinks)
                {
                    errors.Add(new FieldError($"Profile.Links[{index}].Platform",
                        $"You can add up to {SocialLinkRules.MaxOtherLinks} Other links."));
                    continue;
                }
            }
            else if (!seen.Add(platform))
            {
                errors.Add(new FieldError($"Profile.Links[{index}].Platform",
                    $"You already added {SocialLinkRules.DisplayName(platform)}."));
                continue;
            }

            var label = Clean(link.Label);
            if (platform == SocialPlatform.Other
                && (label == null || label.Length > 30 || label.Any(char.IsControl)))
            {
                errors.Add(new FieldError($"Profile.Links[{index}].Label", "Give this link a label (up to 30 characters)."));
                continue;
            }

            if (platform != SocialPlatform.Other && label != null)
            {
                errors.Add(new FieldError($"Profile.Links[{index}].Label", "Only Other links can have a custom label."));
                continue;
            }

            if (!SocialLinkRules.TryNormalize(platform, link.Value, out var normalized, out var error, allowHttp: true))
            {
                errors.Add(new FieldError($"Profile.Links[{index}].Value", error));
                continue;
            }

            links.Add(new ArtistSettingsLinkViewModel
            {
                Platform = platform.ToString(),
                Label = label,
                Value = normalized,
                IsPublic = link.IsPublic
            });
        }

        return links;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        for (Exception? cause = exception; cause != null; cause = cause.InnerException)
        {
            if (cause is SqlException sqlException && sqlException.Number is 2601 or 2627)
                return true;
        }

        return false;
    }
}

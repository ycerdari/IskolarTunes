using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace IskolarTunes.Services;

public record FieldError(string Field, string Message);

public class ProfileService
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    public ProfileService(ApplicationDbContext db, UserManager<ApplicationUser> users)
    {
        _db = db;
        _users = users;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<ProfileEditViewModel?> LoadAsync(string userId)
    {
        var u = await _db.Users.AsNoTracking()
            .Include(x => x.SocialLinks)
            .FirstOrDefaultAsync(x => x.Id == userId);
        if (u == null) return null;

        return new ProfileEditViewModel
        {
            Username = u.UserName ?? string.Empty,
            Email = u.Email ?? string.Empty,
            PhoneNumber = u.PhoneNumber,
            FullName = u.FullName ?? string.Empty,
            College = u.College,
            Program = u.Program,
            Birthdate = u.Birthdate,
            Bio = u.Bio,
            Location = u.Location,
            Website = u.Website,
            Pronouns = u.Pronouns,
            PublicFields = u.PublicFields | ProfileField.FullName,
            Links = u.SocialLinks.OrderBy(l => l.Id).ToList()
        };
    }

    // Returns the list of problems. An empty list means everything was saved.
    public async Task<List<FieldError>> SaveAsync(string userId, ProfileInput input)
    {
        var errors = new List<FieldError>();

        if (input.Links is null)
            return [new FieldError("Links", "The links list is required.")];
        if (input.PublicFields is null)
            return [new FieldError("PublicFields", "The public fields list is required.")];
        if (string.IsNullOrWhiteSpace(input.FullName)
            || input.FullName.Trim().Length is < 2 or > 100)
            return [new FieldError("FullName", "Use 2 to 100 characters for your name.")];

        var college = Clean(input.College);
        if (college?.Length > 100)
            errors.Add(new FieldError("College", "Use at most 100 characters for your college or department."));

        if (input.Birthdate is { } b && (b.Year < 1900 || b > DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))))
            errors.Add(new FieldError("Birthdate", "Enter a real birthdate."));

        string? website = null;
        if (Clean(input.Website) is { } rawWebsite)
        {
            if (!SocialLinkRules.TryNormalize(SocialPlatform.Website, rawWebsite, out var w, out var werr))
                errors.Add(new FieldError("Website", werr));
            else if (w.Length > 200)
                errors.Add(new FieldError("Website", "Use at most 200 characters."));
            else
                website = w;
        }

        var links = new List<UserSocialLink>();
        if (input.Links.Count > SocialLinkRules.MaxLinks)
        {
            errors.Add(new FieldError("Links", $"You can add up to {SocialLinkRules.MaxLinks} links."));
        }
        else
        {
            var seen = new HashSet<SocialPlatform>();
            var others = 0;

            for (var i = 0; i < input.Links.Count; i++)
            {
                var l = input.Links[i];
                if (l == null)
                {
                    errors.Add(new FieldError($"Links[{i}]", "The link entry is required."));
                    continue;
                }

                if (!Enum.TryParse<SocialPlatform>(l.Platform, true, out var platform)
                    || !Enum.IsDefined(platform) || platform == SocialPlatform.Website)
                {
                    errors.Add(new FieldError($"Links[{i}].Platform", "Choose a platform."));
                    continue;
                }

                if (platform == SocialPlatform.Other)
                {
                    if (++others > SocialLinkRules.MaxOtherLinks)
                    {
                        errors.Add(new FieldError($"Links[{i}].Platform",
                            $"You can add up to {SocialLinkRules.MaxOtherLinks} Other links."));
                        continue;
                    }
                }
                else if (!seen.Add(platform))
                {
                    errors.Add(new FieldError($"Links[{i}].Platform",
                        $"You already added {SocialLinkRules.DisplayName(platform)}. Use Other for more."));
                    continue;
                }

                string? label = null;
                if (platform == SocialPlatform.Other)
                {
                    label = Clean(l.Label);
                    if (label == null || label.Length > 30 || label.Any(char.IsControl))
                    {
                        errors.Add(new FieldError($"Links[{i}].Label", "Give this link a label (up to 30 characters)."));
                        continue;
                    }
                }

                if (!SocialLinkRules.TryNormalize(platform, l.Value, out var normalized, out var err, allowHttp: true))
                {
                    errors.Add(new FieldError($"Links[{i}].Value", err));
                    continue;
                }

                links.Add(new UserSocialLink
                {
                    UserId = userId,
                    Platform = platform,
                    Label = label,
                    Value = normalized,
                    IsPublic = l.IsPublic
                });
            }
        }

        if (errors.Count > 0) return errors;

        var user = await _db.Users.Include(u => u.SocialLinks).FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
        {
            errors.Add(new FieldError(string.Empty, "Account not found."));
            return errors;
        }

        var publicFields = ProfileField.FullName;
        foreach (var name in input.PublicFields)
        {
            if (!Enum.TryParse<ProfileField>(name, true, out var field)
                || !Enum.IsDefined(field)
                || field == ProfileField.None)
            {
                errors.Add(new FieldError("PublicFields", "One or more selected public fields are invalid."));
                continue;
            }

            publicFields |= field;
        }
        if (errors.Count > 0) return errors;

        var phone = Clean(input.PhoneNumber);
        await using var transaction = await _db.Database.BeginTransactionAsync();

        if (phone != user.PhoneNumber)
        {
            var result = await _users.SetPhoneNumberAsync(user, phone);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync();
                return result.Errors
                    .Select(e => new FieldError("PhoneNumber", e.Description))
                    .ToList();
            }
        }

        user.FullName = input.FullName.Trim();
        user.College = college;
        user.Program = Clean(input.Program);
        user.Birthdate = input.Birthdate;
        user.Bio = Clean(input.Bio);
        user.Location = Clean(input.Location);
        user.Website = website;
        user.Pronouns = Clean(input.Pronouns);
        user.PublicFields = publicFields;

        _db.UserSocialLinks.RemoveRange(user.SocialLinks.ToList());
        _db.UserSocialLinks.AddRange(links);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return errors;
    }

    // What another person may see. Only allowed columns are selected, so private data never leaves the database.
    public async Task<PublicProfileViewModel?> GetPublicAsync(string targetId, string viewerId)
    {
        var u = await _db.Users.AsNoTracking()
            .Where(x => x.Id == targetId)
            .Select(x => new
            {
                x.College,
                x.Program,
                x.Birthdate,
                x.Bio,
                x.Location,
                x.Website,
                x.Pronouns,
                x.PublicFields,
                Links = x.SocialLinks
                    .Where(l => l.IsPublic)
                    .OrderBy(l => l.Id)
                    .Select(l => new { l.Platform, l.Label, l.Value })
                    .ToList()
            })
            .FirstOrDefaultAsync();
        if (u == null) return null;

        var isMe = targetId == viewerId;
        var prefs = await _db.UserSettings.AsNoTracking()
            .Where(s => s.UserId == targetId && (s.Key == "vis" || s.Key == "pubplays"))
            .ToDictionaryAsync(s => s.Key, s => s.Value);

        var profile = new PublicProfileViewModel
        {
            ShowPlays = isMe || prefs.GetValueOrDefault("pubplays") != "0"
        };

        // "vis" = 1 means Only me
        if (!isMe && prefs.GetValueOrDefault("vis") == "1") return profile;

        var pub = u.PublicFields;
        if (pub.HasFlag(ProfileField.College)) profile.College = u.College;
        if (pub.HasFlag(ProfileField.Program)) profile.Program = u.Program;
        if (pub.HasFlag(ProfileField.Pronouns)) profile.Pronouns = u.Pronouns;
        if (pub.HasFlag(ProfileField.Location)) profile.Location = u.Location;
        if (pub.HasFlag(ProfileField.Bio)) profile.Bio = u.Bio;

        if (pub.HasFlag(ProfileField.Birthdate) && u.Birthdate is { } b)
            profile.Birthdate = b.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);

        if (pub.HasFlag(ProfileField.Website) && u.Website != null
            && u.Website.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            profile.Website = u.Website;

        foreach (var l in u.Links)
        {
            var href = SocialLinkRules.ToHref(l.Platform, l.Value);
            if (href != null
                && !href.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                && !href.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) continue;

            profile.Links.Add(new PublicLinkViewModel
            {
                Name = l.Platform == SocialPlatform.Other ? (l.Label ?? "Link") : SocialLinkRules.DisplayName(l.Platform),
                Text = LinkText(l.Platform, l.Value),
                Href = href
            });
        }

        return profile;
    }

    private static string LinkText(SocialPlatform platform, string value)
    {
        if (platform == SocialPlatform.Discord) return value;
        if (platform == SocialPlatform.Telegram) return "@" + value;
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
            return host + uri.AbsolutePath.TrimEnd('/');
        }
        return value;
    }

    // Everything we store about one person, for "Export my data".
    public async Task<object?> ExportAsync(string userId)
    {
        var u = await _db.Users.AsNoTracking()
            .Include(x => x.SocialLinks)
            .FirstOrDefaultAsync(x => x.Id == userId);
        if (u == null) return null;

        var settings = await _db.UserSettings.AsNoTracking()
            .Where(s => s.UserId == userId)
            .ToDictionaryAsync(s => s.Key, s => s.Value);

        var tracks = await _db.Tracks.AsNoTracking()
            .Where(t => t.UploaderId == userId)
            .OrderBy(t => t.UploadedAt)
            .Select(t => new { t.Id, t.Title, t.Genre, t.UploadedAt, t.PlayCount, LikeCount = t.Likes.Count() })
            .ToListAsync();
        var songStories = await _db.SongStoryChapters.AsNoTracking()
            .Where(c => c.Track.UploaderId == userId)
            .OrderBy(c => c.TrackId).ThenBy(c => c.StartSeconds)
            .Select(c => new { c.TrackId, c.StartSeconds, c.Title, c.Body, c.Status })
            .ToListAsync();
        var artist = await _db.ArtistProfiles.AsNoTracking()
            .Where(profile => profile.UserId == userId)
            .Select(profile => new { profile.StageName, profile.Status, profile.IsVerified })
            .SingleOrDefaultAsync();

        var collaborationRequests = await _db.CollaborationRequests.AsNoTracking()
            .Where(r => r.OwnerId == userId)
            .Select(r => new { r.Id, r.Role, r.Genre, r.ProjectType, r.Status, r.CreatedAt }).ToListAsync();
        var collaborationApplications = await _db.CollaborationApplications.AsNoTracking()
            .Where(a => a.ApplicantId == userId)
            .Select(a => new { a.RequestId, a.Status, a.CreatedAt }).ToListAsync();
        var sessionAuditions = await _db.SessionAuditions.AsNoTracking()
            .Where(a => a.ArtistId == userId)
            .Select(a => new { a.SessionId, a.TrackId, a.Status, a.CreatedAt }).ToListAsync();

        return new
        {
            exportedAt = DateTime.UtcNow,
            account = new { u.UserName, u.Email, u.PhoneNumber, u.CreatedAt, u.TwoFactorEnabled },
            artist,
            profile = new
            {
                u.FullName,
                u.College,
                u.Program,
                Birthdate = u.Birthdate?.ToString("yyyy-MM-dd"),
                u.Bio,
                u.Location,
                u.Website,
                u.Pronouns,
                publicFields = u.PublicFields.ToString()
            },
            socialLinks = u.SocialLinks.OrderBy(l => l.Id)
                .Select(l => new { platform = l.Platform.ToString(), l.Label, l.Value, l.IsPublic }),
            settings,
            tracks,
            collaborationRequests,
            collaborationApplications,
            sessionAuditions,
            songStories,
            mixRules = await _db.SmartMixes.AsNoTracking().Where(m => m.OwnerId == userId).ToListAsync(),
            resume = await _db.PlaybackBookmarks.AsNoTracking().SingleOrDefaultAsync(b => b.UserId == userId),
            sharedPlaylists = await _db.PlaylistGuests.Where(g => g.UserId == userId)
                .Select(g => new { g.PlaylistId, g.CanEdit }).ToListAsync(),
            lyrics = await _db.Lyrics.Where(l => _db.Tracks.Any(t => t.Id == l.TrackId && t.UploaderId == userId))
                .Select(l => new { l.TrackId, l.Text, l.InstrumentalId, l.AllowOffline }).ToListAsync()
        };
    }
}
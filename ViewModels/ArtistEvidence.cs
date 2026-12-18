using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace IskolarTunes.ViewModels;

// External login also accepts listener signups. Only artist paths call ValidateEvidence.
public class ArtistEvidence
{
    public string? SampleUrl { get; set; }
    public string? Contribution { get; set; }
    public bool RightsConfirmed { get; set; }

    public static Uri? SampleLink(string? value)
    {
        if (value is not { Length: > 0 and <= 1000 } || value.Any(char.IsWhiteSpace)
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || !uri.IsWellFormedOriginalString()
            || uri.UserInfo.Length != 0 || uri.HostNameType != UriHostNameType.Dns
            || uri.IsLoopback || !uri.Host.Contains('.') || !uri.IsDefaultPort)
            return null;
        return uri;
    }

    public void ValidateEvidence(ModelStateDictionary errors, string prefix = "Input.")
    {
        SampleUrl = SampleUrl?.Trim();
        Contribution = Contribution?.Trim();
        if (SampleLink(SampleUrl) == null)
            errors.AddModelError(prefix + nameof(SampleUrl), "Enter an HTTPS link to a song or portfolio on a public website.");
        if (Contribution is not { Length: >= 20 and <= 500 })
            errors.AddModelError(prefix + nameof(Contribution), "Describe your contribution in 20 to 500 characters.");
        if (!RightsConfirmed)
            errors.AddModelError(prefix + nameof(RightsConfirmed), "Confirm that you have the rights to share your music.");
    }
}

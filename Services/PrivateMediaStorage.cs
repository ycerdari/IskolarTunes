namespace IskolarTunes.Services;

public static class PrivateMediaStorage
{
    public static string Root(IWebHostEnvironment environment)
    {
        var azureSite = Environment.GetEnvironmentVariable(
            "WEBSITE_SITE_NAME");

        if (string.IsNullOrWhiteSpace(azureSite))
        {
            return Path.Combine(
                environment.ContentRootPath,
                "PrivateUploads");
        }

        var home = Environment.GetEnvironmentVariable("HOME");

        if (string.IsNullOrWhiteSpace(home) ||
            !Path.IsPathFullyQualified(home))
        {
            throw new InvalidOperationException(
                "Azure persistent media storage is unavailable.");
        }

        return Path.Combine(
            home,
            "data",
            "IskolarTunes",
            "PrivateUploads");
    }
}
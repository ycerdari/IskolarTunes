using System.Globalization;

namespace IskolarTunes.Services;

public static class TimeHelper
{
    internal static readonly TimeSpan ManilaOffset = TimeSpan.FromHours(8);

    public static DateTime ToManila(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).Add(ManilaOffset);

    public static string Ago(DateTime utc, DateTime? nowUtc = null)
    {
        var instant = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var now = DateTime.SpecifyKind(nowUtc ?? DateTime.UtcNow, DateTimeKind.Utc);
        var elapsed = now - instant;

        if (elapsed < TimeSpan.Zero || elapsed < TimeSpan.FromMinutes(1)) return "now";
        if (elapsed < TimeSpan.FromHours(1)) return $"{(int)elapsed.TotalMinutes}m";
        if (elapsed < TimeSpan.FromDays(1)) return $"{(int)elapsed.TotalHours}h";
        if (elapsed < TimeSpan.FromDays(30)) return $"{(int)elapsed.TotalDays}d";

        return ToManila(instant).ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
    }
}

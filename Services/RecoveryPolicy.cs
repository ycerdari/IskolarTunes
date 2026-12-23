using System.Text.RegularExpressions;

namespace IskolarTunes.Services;

// Only replay explicitly reviewed reads. Never derive a destination from returnUrl.
public static partial class RecoveryPolicy
{
    [GeneratedRegex(@"^/(?:home(?:/index)?|library(?:/folders/[0-9]+|/history)?|tracks(?:/details/[0-9]+|/trending)?|search|collections/[a-z-]+(?:/[0-9]+)?|playlists/details/[0-9]+|notifications|playback/(?:tracks|next|lyrics/[0-9]+)|media/info|notifications/count|playlists/choices)/?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReadPath();

    private static readonly HashSet<string> ReadKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "q", "sort", "view", "filter", "page", "type", "find", "choices", "queue",
        "search", "genre", "college", "user", "id", "ids", "exclude", "tab", "offset"
    };

    public static bool IsAbortedRead(HttpRequest request, int sqlErrorNumber) =>
        sqlErrorNumber == 0 && request.HttpContext.RequestAborted.IsCancellationRequested && CanRetry(request);

    public static bool CanRetry(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) || request.ContentLength > 0 ||
            request.Headers.ContainsKey("Transfer-Encoding")) return false;
        var path = request.Path.Value ?? "";
        if (path.TrimEnd('/').Equals("/Identity/Account/ArtistLogin", StringComparison.OrdinalIgnoreCase))
            return request.Query.Count == 0;
        if (path.TrimEnd('/').Equals("/Identity/Account/Login", StringComparison.OrdinalIgnoreCase))
            return request.Query.Count == 0 || (request.Query.Count == 1 &&
                request.Query.TryGetValue("returnUrl", out var urls) && urls.Count == 1 &&
                Microsoft.AspNetCore.Http.HttpResults.RedirectHttpResult.IsLocalUrl(urls[0] ?? ""));
        return (path == "/" || ReadPath().IsMatch(path)) && request.Query.Keys.All(ReadKeys.Contains);
    }

    // Only a connection open can be repeated. The outer gate owns the 90-second
    // deadline and shares this sequence across all waiting requests.
    public static async Task OpenAsync(Func<CancellationToken, Task> open, CancellationToken ct,
        ILogger logger, TimeProvider clock)
    {
        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try { await open(ct); return; }
            catch (Exception ex) when (attempt < 5 && !ct.IsCancellationRequested &&
                (AzureSqlTransientError.IsTransient(ex) || ex is TimeoutException))
            {
                var delay = TimeSpan.FromSeconds(Math.Min(8, 2 * attempt));
                logger.LogWarning("SQL open attempt {Attempt} failed (SQL {Number}). Retrying in {Delay}s.",
                    attempt, AzureSqlTransientError.Number(ex), delay.TotalSeconds);
                await Task.Delay(delay, clock, ct);
            }
        }
    }
}

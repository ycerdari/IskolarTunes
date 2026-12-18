using System.Reflection;

namespace IskolarTunes.Services;

public sealed class AzureAvailabilityMiddleware(RequestDelegate next,
    AzureDatabaseRecovery recovery, ILogger<AzureAvailabilityMiddleware> logger)
{
    private static readonly string Build = typeof(AzureAvailabilityMiddleware).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            // Direct responses, before cookie authentication. Neither endpoint opens SQL.
            if (request.Path.Equals(new PathString("/health/live")))
            {
                await WriteHealthAsync(context, true, "live");
                return;
            }
            if (request.Path.Equals(new PathString("/health/ready")))
            {
                await WriteHealthAsync(context, recovery.IsReady, "last-known-readiness");
                return;
            }
        }

        var document = RecoveryPolicy.CanRetry(request) && !request.Headers.ContainsKey("X-Partial")
            && request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);
        // Hold new byte-range requests during startup without touching authorized
        // streams already playing. The normal media controller still checks access.
        var media = HttpMethods.IsGet(request.Method) &&
            (request.Path.StartsWithSegments("/media/audio") || request.Path.StartsWithSegments("/media/unheard"));
        if (!await recovery.EnsureReadyAsync(context.RequestAborted, document || media))
        {
            await WriteUnavailableAsync(context, "database_not_ready");
            return;
        }

        try { await next(context); }
        catch (Exception ex) when (AzureSqlTransientError.IsTransient(ex))
        {
            recovery.MarkUnavailable();
            // A previously-ready connection went down. Begin a shared probe now
            // so recovery can progress while the client waits for Retry-After.
            await recovery.StartRecoveryAsync();
            // Never replay a controller action, payment, upload or Identity transaction.
            // A streaming response already sent cannot safely be replaced by an error page.
            if (context.Response.HasStarted || context.RequestAborted.IsCancellationRequested) throw;
            await WriteUnavailableAsync(context, "sql_transient", AzureSqlTransientError.Number(ex));
        }
    }

    private static async Task WriteHealthAsync(HttpContext context, bool healthy, string check)
    {
        context.Response.StatusCode = healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.ContentType = "application/json; charset=utf-8";
        if (HttpMethods.IsHead(context.Request.Method)) return;
        await context.Response.WriteAsJsonAsync(new
        {
            status = healthy ? "ok" : "unavailable",
            check,
            release = "azure-availability-v2",
            build = Build
        }, context.RequestAborted);
    }

    private async Task WriteUnavailableAsync(HttpContext context, string reason, int? sqlNumber = null)
    {
        logger.LogWarning("HTTP 503 {Reason} request {RequestId}, SQL {SqlNumber}",
            reason, context.TraceIdentifier, sqlNumber);
        var response = context.Response;
        // Discard incomplete downstream status, redirects and cookies from a failed action.
        var hsts = response.Headers["Strict-Transport-Security"].ToString();
        response.Clear();
        var safe = RecoveryPolicy.CanRetry(context.Request);
        if (safe) response.Headers["X-IskolarTunes-Recovery"] = "retry-read";
        response.Headers["X-Request-ID"] = context.TraceIdentifier;
        response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        response.Headers["Cache-Control"] = "no-store";
        response.Headers["Retry-After"] = "10";
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["X-Frame-Options"] = "DENY";
        response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
        if (!string.IsNullOrEmpty(hsts)) response.Headers["Strict-Transport-Security"] = hsts;

        var wantsHtml = context.Request.Headers["Accept"].ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);
        if (wantsHtml)
        {
            response.ContentType = "text/html; charset=utf-8";
            if (HttpMethods.IsHead(context.Request.Method)) return;
            var nonce = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(18));
            if (safe)
                response.Headers["Content-Security-Policy"] = response.Headers["Content-Security-Policy"].ToString() + $"; script-src 'nonce-{nonce}'";
            // Keep the exact URL, including its fragment, in the browser. Never
            // interpolate the request URL into an error page or storage.
            var retry = safe ? $$"""
                <p id="retryInfo" role="status">Try reloading this page in a moment.</p>
                <script nonce="{{nonce}}">
                (() => {
                    const info = document.getElementById('retryInfo');
                    try {
                        const key = 'it:recovery:v2';
                        const now = Date.now();
                        const [start, count] = JSON.parse(sessionStorage.getItem(key) || '[0,0]');
                        const recent = now - start < 300000;
                        if (recent && count >= 6) return;
                        sessionStorage.setItem(key, JSON.stringify(recent ? [start, count + 1] : [now, 1]));
                        info.textContent = 'We’ll retry this page in 10 seconds.';
                        setTimeout(() => location.reload(), 10000);
                    } catch { /* Storage blocked. Leave manual navigation available. */ }
                })();
                </script>
                """ : "<p>Check whether any changes were saved before submitting again. Restart sign-in if needed.</p>";
            await response.WriteAsync($$"""
                <!doctype html><html lang="en"><head><meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Reconnecting | IskolarTunes</title>
                <style>
                *{box-sizing:border-box}body{margin:0;min-height:100vh;display:grid;place-items:center;background:#160d10;color:#fff4dd;font:16px/1.6 system-ui,sans-serif;padding:24px}main{max-width:640px;width:100%;padding:clamp(24px,6vw,52px);border:1px solid #78542b;border-bottom:4px solid #f6c344;border-radius:20px;background:#35141e}p{color:#efd6be}h1{font-size:clamp(32px,7vw,52px);line-height:1.05;margin:18px 0}a{display:inline-block;padding:11px 18px;background:#f6c344;color:#24131a;font-weight:700;border-radius:8px;text-decoration:none}a:focus-visible{outline:3px solid white;outline-offset:4px}.brand{letter-spacing:.15em;color:#f6c344;font-weight:700}.disc{width:54px;height:54px;border:2px solid #f6c344;border-radius:50%;display:grid;place-items:center;font-weight:800;color:#f6c344}
                </style></head><body><main><div class="disc" aria-hidden="true">IT</div>
                <p class="brand">ISKOLARTUNES / RECONNECTING</p><h1>Getting the music ready.</h1>
                <p>Our database is reconnecting.</p>
                {{retry}}
                <a href="/">Return to Discover</a></main></body></html>
                """, context.RequestAborted);
            return;
        }
        response.ContentType = "application/json; charset=utf-8";
        if (HttpMethods.IsHead(context.Request.Method)) return;
        await response.WriteAsJsonAsync(new
        {
            error = "service_temporarily_unavailable",
            message = "Try again shortly. Check whether any previous write completed before resubmitting."
        }, context.RequestAborted);
    }
}

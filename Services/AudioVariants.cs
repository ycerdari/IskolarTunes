using System.Diagnostics;

namespace IskolarTunes.Services;

// Deployment opt-in. Originals have unique generated filenames and never get overwritten.
public sealed class AudioVariants(IWebHostEnvironment env, IConfiguration config, ILogger<AudioVariants> log)
    : BackgroundService
{
    public static string Name(string original) => Path.GetFileName(original) + ".96.mp3";
    public static bool Available(IWebHostEnvironment env, string original) =>
        File.Exists(Path.Combine(env.ContentRootPath, "PrivateUploads", "variants", Name(original))) &&
        File.Exists(Path.Combine(env.ContentRootPath, "PrivateUploads", "audio", Path.GetFileName(original)));

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var encoder = config["Playback:FfmpegPath"];
        if (string.IsNullOrEmpty(encoder)) return;
        if (!Path.IsPathFullyQualified(encoder) || !File.Exists(encoder))
        {
            log.LogWarning("Playback encoder was not found. Using original audio.");
            return;
        }
        var source = Path.Combine(env.ContentRootPath, "PrivateUploads", "audio");
        var target = Path.Combine(env.ContentRootPath, "PrivateUploads", "variants");
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (Directory.Exists(source))
                {
                    Directory.CreateDirectory(target);
                    foreach (var path in Directory.EnumerateFiles(source))
                    {
                        ct.ThrowIfCancellationRequested();
                        var output = Path.Combine(target, Name(path));
                        if (File.Exists(output) || File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddSeconds(-15)) continue;
                        try { await Encode(encoder, path, output, ct); }
                        catch (Exception ex) when (!ct.IsCancellationRequested)
                        {
                            log.LogWarning(ex, "Could not encode a data saver copy. Keeping the original.");
                        }
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning(ex, "Audio variant scan postponed.");
            }
            await Task.Delay(TimeSpan.FromMinutes(10), ct);
        }
    }

    private static async Task Encode(string encoder, string source, string output, CancellationToken ct)
    {
        using var tags = TagLib.File.Create(source);
        var duration = tags.Properties.Duration.TotalSeconds;
        if (duration <= 0 || duration > 3600 || tags.Properties.AudioBitrate <= 96) return;
        var temp = output + "." + Guid.NewGuid().ToString("N") + ".mp3";
        var start = new ProcessStartInfo(encoder) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "-nostdin", "-loglevel", "error", "-protocol_whitelist", "file",
            "-format_whitelist", "mp3,wav,flac,mov,mp4,m4a,3gp,3g2,mj2,aac,ogg,aiff,asf",
            "-i", source, "-map", "0:a:0", "-map_metadata", "-1", "-vn", "-t", "3601",
            "-threads", "1", "-ac", "2", "-b:a", "96k", "-codec:a", "libmp3lame", temp })
            start.ArgumentList.Add(arg);
        try
        {
            using var job = Process.Start(start) ?? throw new IOException("Unable to start encoder.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromMinutes(5));
            try { await job.WaitForExitAsync(deadline.Token); }
            catch (OperationCanceledException)
            {
                if (!job.HasExited) job.Kill(entireProcessTree: true);
                await job.WaitForExitAsync(CancellationToken.None);
                throw;
            }
            if (job.ExitCode != 0) throw new IOException("Audio encoder failed.");
            using (var result = TagLib.File.Create(temp))
                if (Math.Abs(result.Properties.Duration.TotalSeconds - duration) > 1) return;
            if (File.Exists(source)) File.Move(temp, output);
        }
        finally { File.Delete(temp); }
    }
}

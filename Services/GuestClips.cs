using IskolarTunes.Data;

namespace IskolarTunes.Services;

// Separately approved excerpts only. No original audio, range requests or browser-side time limits.
public static class GuestClips
{
    private const int Rate = 22050;
    private static string? ApprovedPath(IWebHostEnvironment env, string audio)
    {
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(audio), "N", out var key)) return null;
        return Path.Combine(PrivateMediaStorage.Root(env), "guest-previews", $"{key:N}.pcm");
    }

    public static bool Available(IWebHostEnvironment env, string audio, int seconds) =>
        seconds > 5 && (DatabaseSeeder.DemoFrequency(audio) != null || File.Exists(ApprovedPath(env, audio)));

    public static async Task<byte[]?> ReadAsync(IWebHostEnvironment env, string audio, int seconds, CancellationToken ct)
    {
        if (seconds <= 5) return null;
        if (DatabaseSeeder.DemoFrequency(audio) is int frequency)
            return DatabaseSeeder.CreateDemoWave(frequency, 4);

        var path = ApprovedPath(env, audio);
        if (path == null) return null;
        try
        {
            await using var source = File.OpenRead(path);
            var length = (int)Math.Min(source.Length, Math.Min(20, seconds / 2) * Rate * 2);
            length -= length % 2;
            if (length == 0) return null;
            using var output = new MemoryStream(length + 44);
            using var writer = new BinaryWriter(output);
            writer.Write("RIFF"u8);
            writer.Write(36 + length);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(Rate);
            writer.Write(Rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(length);
            output.SetLength(44 + length);
            await source.ReadExactlyAsync(output.GetBuffer().AsMemory(44, length), ct);
            return output.GetBuffer();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}

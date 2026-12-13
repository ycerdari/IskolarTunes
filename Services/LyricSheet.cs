using System.Globalization;
using System.Text.RegularExpressions;

namespace IskolarTunes.Services;

public sealed record LyricLine(int? Milliseconds, string Text);

public static partial class LyricSheet
{
    [GeneratedRegex(@"^\[([0-9]{1,3}):([0-5][0-9])(?:\.([0-9]{1,3}))?\]\s*(.*)$")]
    private static partial Regex Timestamp();

    // Accept either plain text or one cue per line with strictly increasing times.
    public static IReadOnlyList<LyricLine> Parse(string text, int seconds)
    {
        if (text.Length > 32000 || text.Contains('\uFFFD') || text.Contains('\0'))
            throw new FormatException("Use UTF-8 text up to 32,000 characters.");
        var result = new List<LyricLine>();
        var last = -1;
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (result.Count == 500 || line.Length > 500)
                throw new FormatException("Use up to 500 lines and 500 characters per line.");
            var m = Timestamp().Match(line);
            if (m.Success)
            {
                int Read(int index) => int.Parse(m.Groups[index].Value, CultureInfo.InvariantCulture);
                int time = (Read(1) * 60 + Read(2)) * 1000 +
                    int.Parse(m.Groups[3].Value.PadRight(3, '0'), CultureInfo.InvariantCulture);
                if (time <= last || time >= seconds * 1000L || m.Groups[4].Value.Length == 0)
                    throw new FormatException("Give each line a unique increasing time within the song and some text.");
                last = time;
                result.Add(new(time, m.Groups[4].Value));
            }
            else
            {
                if (line.StartsWith('[') && line.Length > 1 && char.IsDigit(line[1]))
                    throw new FormatException("Check the timestamp. Use [00:12.50] before each line.");
                result.Add(new(null, line));
            }
        }
        if (last >= 0 && result.Any(l => l.Milliseconds == null))
            throw new FormatException("Time every line or use plain text throughout.");
        return result;
    }
}

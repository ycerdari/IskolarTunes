namespace IskolarTunes.Services;

public static class SongStoryRules
{
    public const int MaxChapters = 20;
    public static bool ValidTimestamp(int seconds, int duration) => seconds >= 0 && seconds < duration;
    public static string FormatTimestamp(int seconds) => $"{seconds / 60}:{seconds % 60:00}";
}

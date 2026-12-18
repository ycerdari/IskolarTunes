namespace IskolarTunes.Models;

public static class Colleges
{
    public const string Other = "Other";
    public const string None = "None";

    // PUP's undergraduate units. Keep existing codes stable across profiles, tracks and stamps.
    public static readonly string[] Filters =
    [
        "CCIS", "CAL", "CE", "COC", "CADBE", "CAF", "CBA", "CHK", "COED",
        "CPSPA", "CS", "CSSD", "CTHTM", "ITECH", "OUS"
    ];

    public static readonly string[] Choices = [.. Filters, Other];
    public static readonly string[] ArtistRegistrationChoices = [.. Filters, None, Other];

    public static string ForTrackMetadata(string? college) =>
        college != null && Choices.Contains(college, StringComparer.Ordinal) ? college : Other;
}
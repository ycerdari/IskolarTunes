namespace IskolarTunes.ViewModels;

public sealed class LibraryFolderViewModel
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public IReadOnlyList<LibraryFolderEntryViewModel> Items { get; init; } = [];
    public int Page { get; init; }
    public bool HasMore { get; init; }
    public string Find { get; init; } = "";
    public int ChoicePage { get; init; }
    public bool MoreChoices { get; init; }
    public IReadOnlyList<LibraryFolderEntryOption> Options { get; init; } = [];
}

public sealed class LibraryFolderEntryViewModel
{
    public int Id { get; init; }
    public string Kind { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Creator { get; init; } = string.Empty;
    public int? TrackId { get; init; }
    public int? PlaylistId { get; init; }
    public int? ReleaseId { get; init; }
    public string? ArtistName { get; init; }
    public string? Genre { get; init; }
    public string? College { get; init; }
    public int DurationSeconds { get; init; }
    public bool HasCover { get; init; }
    public IReadOnlyList<int> QueueTrackIds { get; set; } = [];
}

public sealed class LibraryFolderEntryOption
{
    public string Value { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
}

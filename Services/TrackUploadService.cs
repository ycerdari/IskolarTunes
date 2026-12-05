using IskolarTunes.ViewModels;

namespace IskolarTunes.Services;

public sealed record TrackUploadValidationResult(
    IReadOnlyList<string> Errors,
    int? DurationSeconds,
    string? FileFormat)
{
    public bool IsValid => Errors.Count == 0;
}

public sealed class TrackUploadService
{
    private const string UnsupportedFileMessage =
        "That file type is not supported. Use MP3, M4A, WAV, FLAC, AAC, OGG, OPUS, AIFF or WMA.";
    private const string UnreadableDurationMessage = "We couldn't read this file's length. Try another file.";

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".m4a", ".wav", ".flac", ".aac", ".ogg", ".oga", ".opus", ".aiff", ".aif", ".wma"
    };

    public TrackUploadValidationResult Validate(
        TrackFormViewModel input,
        IReadOnlyCollection<TrackGenreOptionViewModel> availableGenres,
        long maxAudioBytes,
        bool audioRequired)
    {
        var errors = new List<string>();
        int? durationSeconds = null;
        string? fileFormat = null;
        var audioFile = input.AudioFile;

        if (audioFile == null && audioRequired)
        {
            errors.Add("Choose an audio file.");
        }
        else if (audioFile != null)
        {
            var extension = Path.GetExtension(audioFile.FileName);
            var supportedExtension = SupportedExtensions.Contains(extension);
            if (!supportedExtension)
                errors.Add(UnsupportedFileMessage);

            if (audioFile.Length > maxAudioBytes)
                errors.Add($"That file is too large. The maximum size is {maxAudioBytes / (1024 * 1024)} MB.");

            if (supportedExtension && audioFile.Length <= maxAudioBytes)
            {
                durationSeconds = ReadDurationSeconds(audioFile);
                if (durationSeconds == null)
                    errors.Add(UnreadableDurationMessage);
                else
                    fileFormat = extension.TrimStart('.').ToUpperInvariant();
            }
        }

        if (string.IsNullOrWhiteSpace(input.Title))
            errors.Add("Add a track title.");
        else if (input.Title.Trim().Length > 80)
            errors.Add("Track titles must be 80 characters or fewer.");

        if (input.GenreIds.Count == 0)
            errors.Add("Pick at least one genre.");
        if (input.GenreIds.Count > 5)
            errors.Add("You can pick up to 5 genres.");
        if (input.GenreIds.Distinct().Count() != input.GenreIds.Count)
            errors.Add("Choose each genre only once.");
        if (input.GenreIds.Any(id => availableGenres.All(genre => genre.Id != id)))
            errors.Add("One or more selected genres are unavailable.");
        if (input.CustomGenreName?.Trim().Length > 40)
            errors.Add("Custom genre names must be 40 characters or fewer.");

        if (!input.RightsConfirmed)
            errors.Add("Confirm that you own the rights to this music.");

        if (input.FeaturedArtists?.Trim().Length > 80)
            errors.Add("Featured artists must be 80 characters or fewer.");
        if (string.IsNullOrWhiteSpace(input.ReleaseTitle))
            errors.Add("Add a release or album title.");
        else if (input.ReleaseTitle.Trim().Length > 80)
            errors.Add("Release or album titles must be 80 characters or fewer.");
        if (input.CustomReleaseType?.Trim().Length > 40)
            errors.Add("Custom release types must be 40 characters or fewer.");
        if (input.Description?.Trim().Length > 500)
            errors.Add("Descriptions must be 500 characters or fewer.");
        if (!Enum.IsDefined(input.ReleaseType))
            errors.Add("Choose a valid release type.");
        if (!Enum.IsDefined(input.Visibility))
            errors.Add("Choose a valid visibility.");

        return new TrackUploadValidationResult(errors, durationSeconds, fileFormat);
    }

    private static int? ReadDurationSeconds(IFormFile file)
    {
        try
        {
            using var taggedFile = TagLib.File.Create(new UploadFileAbstraction(file));
            var duration = taggedFile.Properties.Duration;
            return duration <= TimeSpan.Zero ? null : Math.Max(1, (int)Math.Ceiling(duration.TotalSeconds));
        }
        catch (TagLib.CorruptFileException)
        {
            return null;
        }
        catch (TagLib.UnsupportedFormatException)
        {
            return null;
        }
        catch (EndOfStreamException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private sealed class UploadFileAbstraction(IFormFile file) : TagLib.File.IFileAbstraction
    {
        public string Name { get; } = Path.GetFileName(file.FileName);

        public Stream ReadStream => file.OpenReadStream();

        public Stream WriteStream => throw new NotSupportedException();

        public void CloseStream(Stream stream) => stream.Dispose();
    }
}

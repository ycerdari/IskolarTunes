using IskolarTunes.Services;
using IskolarTunes.ViewModels;

namespace IskolarTunes.NUnit.Tests;

[TestFixture]
public sealed class StudioValidationTests
{
    private const long AudioLimit = 30 * 1024 * 1024;
    private static readonly TrackGenreOptionViewModel[] Genres =
    [
        new() { Id = 1, Name = "OPM" }, new() { Id = 2, Name = "Indie" },
        new() { Id = 3, Name = "Pop" }, new() { Id = 4, Name = "Folk" },
        new() { Id = 5, Name = "Rock" }, new() { Id = 6, Name = "Jazz" }
    ];

    private static TrackFormViewModel ValidForm() => new()
    {
        Title = "After Class",
        ReleaseTitle = "Campus Sessions",
        GenreIds = [1],
        RightsConfirmed = true
    };

    [TestCase(0, "Pick at least one genre.")]
    [TestCase(1, null)]
    [TestCase(5, null)]
    [TestCase(6, "You can pick up to 5 genres.")]
    public void Edit_RequiresOneToFiveGenres(int count, string? expectedError)
    {
        // Arrange
        var form = ValidForm();
        form.GenreIds = Enumerable.Range(1, count).ToList();
        var service = new TrackUploadService();
        string[] expected = expectedError is null ? [] : [expectedError];

        // Act
        var result = service.Validate(form, Genres, AudioLimit, audioRequired: false);

        // Assert
        Assert.That(result.Errors, Is.EqualTo(expected));
    }

    [TestCase(1, "Choose each genre only once.")]
    [TestCase(99, "One or more selected genres are unavailable.")]
    public void Edit_RejectsInvalidSecondGenre(int secondId, string expectedError)
    {
        // Arrange
        var form = ValidForm();
        form.GenreIds.Add(secondId);
        var service = new TrackUploadService();

        // Act
        var result = service.Validate(form, Genres, AudioLimit, audioRequired: false);

        // Assert
        Assert.That(result.Errors, Is.EqualTo(new[] { expectedError }));
    }

    [Test]
    public void NewUpload_ReportsMissingAudioAndRightsInFormOrder()
    {
        // Arrange
        var form = ValidForm();
        form.RightsConfirmed = false;
        var service = new TrackUploadService();

        // Act
        var result = service.Validate(form, Genres, AudioLimit, audioRequired: true);

        // Assert
        Assert.That(result.Errors, Is.EqualTo(new[]
        {
            "Choose an audio file.",
            "Confirm that you own the rights to this music."
        }));
    }
}

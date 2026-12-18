using Microsoft.AspNetCore.Http;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;

namespace IskolarTunes.Tests;

public sealed class TrackUploadExtensionTests
{
    [Theory]
    [InlineData("song.raw")]
    [InlineData("song.pcm")]
    [InlineData("song.WMA")]
    [InlineData("song.aiff")]
    [InlineData("song.aif")]
    public void Validate_RejectsUnsupportedFormats(string fileName)
    {
        var file = new FormFile(new MemoryStream(new byte[100]), 0, 100, "AudioFile", fileName);
        var input = new TrackFormViewModel
        {
            Title = "t",
            ReleaseTitle = "r",
            GenreIds = [1],
            RightsConfirmed = true,
            AudioFile = file
        };
        var genres = new[] { new TrackGenreOptionViewModel { Id = 1, Name = "Pop" } };

        var result = new TrackUploadService().Validate(input, genres, 30 * 1024 * 1024, audioRequired: true);

        Assert.Contains(result.Errors, e => e.StartsWith("That file type is not supported"));
    }
}
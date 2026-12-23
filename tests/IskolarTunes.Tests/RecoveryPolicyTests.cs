using IskolarTunes.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace IskolarTunes.Tests;

public class RecoveryPolicyTests
{
    [Theory]
    [InlineData("GET", "/", true)]
    [InlineData("GET", "/Identity/Account/ArtistLogin", true)]
    [InlineData("GET", "/Identity/Account/ArtistLogin?handler=Complete", false)]
    [InlineData("GET", "/Identity/Account/Login?ReturnUrl=%2Flibrary%3Fpage%3D2", true)]
    [InlineData("GET", "/Identity/Account/Login?ReturnUrl=//example.org", false)]
    [InlineData("GET", "/Identity/Account/Login?handler=Callback", false)]
    [InlineData("GET", "/Identity/Account/ExternalLogin?handler=Callback", false)]
    [InlineData("GET", "/signin-google?code=x", false)]
    [InlineData("GET", "/Identity/Account/ResetPassword?code=x", false)]
    [InlineData("GET", "/library/folders/4?find=Music", true)]
    [InlineData("GET", "/collections/release/3?queue=true", true)]
    [InlineData("GET", "/notifications/count", true)]
    [InlineData("GET", "/playback/tracks?ids=1&ids=2", true)]
    [InlineData("GET", "/search?q=a%26b", true)]
    [InlineData("GET", "/?state=x", false)]
    [InlineData("GET", "/library/createplaylist", false)]
    [InlineData("POST", "/Identity/Account/Login", false)]
    [InlineData("POST", "/", false)]
    [InlineData("POST", "/Tracks/RecordPlay", false)]
    [InlineData("HEAD", "/", false)]
    public void OnlyApprovedReadsAreRetried(string method, string url, bool allowed)
    {
        var request = new DefaultHttpContext().Request;
        var parts = url.Split('?', 2);
        request.Method = method;
        request.Path = parts[0];
        if (parts.Length == 2) request.QueryString = new QueryString("?" + parts[1]);
        Assert.Equal(allowed, RecoveryPolicy.CanRetry(request));
    }

    [Theory]
    [InlineData("GET", "/playback/tracks", true, 0, true)]
    [InlineData("GET", "/playback/tracks", false, 0, false)]
    [InlineData("GET", "/playback/tracks", true, -2, false)]
    [InlineData("GET", "/playback/tracks", true, 40613, false)]
    [InlineData("POST", "/Tracks/RecordPlay", true, 0, false)]
    [InlineData("GET", "/signin-google", true, 0, false)]
    public void ClientCancellationRequiresAnAbortedReadAndNoDatabaseError(
        string method, string path, bool disconnected, int number, bool expected)
    {
        var context = new DefaultHttpContext { RequestAborted = new CancellationToken(disconnected) };
        context.Request.Method = method;
        context.Request.Path = path;
        Assert.Equal(expected, RecoveryPolicy.IsAbortedRead(context.Request, number));
    }

    [Fact]
    public async Task TransientOpenFailureRecoversWithoutRepeatingWork()
    {
        var opens = 0;
        var work = 0;
        var gate = new DatabaseRecoveryGate(async ct =>
        {
            await RecoveryPolicy.OpenAsync(_ => ++opens == 1
                ? Task.FromException(new TimeoutException()) : Task.CompletedTask,
                ct, NullLogger.Instance, TimeProvider.System);
            Interlocked.Increment(ref work);
        }, TimeProvider.System, CancellationToken.None, NullLogger.Instance, TimeSpan.FromSeconds(15));
        var visitors = Enumerable.Range(0, 10).Select(_ => gate.EnsureReadyAsync(CancellationToken.None));
        Assert.All(await Task.WhenAll(visitors), result => Assert.True(result));
        Assert.Equal(2, opens);
        Assert.Equal(1, work);
    }

    [Fact]
    public async Task PermanentFailuresStopImmediately()
    {
        var calls = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecoveryPolicy.OpenAsync(_ => { calls++; throw new InvalidOperationException(); },
                CancellationToken.None, NullLogger.Instance, TimeProvider.System));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task CancellationStopsBackoff()
    {
        using var stop = new CancellationTokenSource();
        var calls = 0;
        var task = RecoveryPolicy.OpenAsync(_ => { calls++; throw new TimeoutException(); },
            stop.Token, NullLogger.Instance, TimeProvider.System);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Equal(1, calls);
    }
}

using IskolarTunes.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace IskolarTunes.Tests;

public sealed class RecoveryBudgetTests
{
    [Fact]
    public async Task ExtendedWaitSharesRecoveryWithoutChangingOtherRequests()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var gate = new DatabaseRecoveryGate(ct =>
        {
            Interlocked.Increment(ref calls);
            return release.Task.WaitAsync(ct);
        }, TimeProvider.System, timeout.Token, NullLogger.Instance, TimeSpan.Zero);

        var navigation = gate.EnsureReadyAsync(timeout.Token, TimeSpan.FromSeconds(20));
        Assert.False(await gate.EnsureReadyAsync(timeout.Token));
        Assert.False(navigation.IsCompleted);
        release.SetResult();
        Assert.True(await navigation);
        Assert.True(await gate.EnsureReadyAsync(timeout.Token));
        Assert.Equal(1, calls);
    }
}

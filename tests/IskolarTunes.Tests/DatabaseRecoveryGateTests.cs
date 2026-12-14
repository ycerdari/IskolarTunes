using IskolarTunes.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace IskolarTunes.Tests;

public sealed class DatabaseRecoveryGateTests
{
    // These tests verify recovery behavior, not machine/thread-pool speed.
    private static readonly TimeSpan TestWait = TimeSpan.FromSeconds(30);

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now += duration;
    }

    [Fact]
    public async Task ConcurrentVisitorsShareInitializationAndReadyRequestsDoNotProbe()
    {
        var calls = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new DatabaseRecoveryGate(async ct =>
        {
            Interlocked.Increment(ref calls);
            entered.SetResult();
            await release.Task.WaitAsync(ct);
        }, new ManualClock(), CancellationToken.None, NullLogger.Instance, TestWait);

        Assert.False(gate.IsReady);
        Assert.Equal(0, calls);
        var first = gate.EnsureReadyAsync(CancellationToken.None);
        await entered.Task.WaitAsync(TestWait);
        var others = Enumerable.Range(0, 10).Select(_ => gate.EnsureReadyAsync(CancellationToken.None)).ToArray();
        release.SetResult();
        Assert.True(await first);
        Assert.All(await Task.WhenAll(others), ready => Assert.True(ready));
        Assert.True(await gate.EnsureReadyAsync(CancellationToken.None));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task FailedInitializationIsContainedAndNextVisitorCanRecoverAfterCooldown()
    {
        var clock = new ManualClock();
        var calls = 0;
        var gate = new DatabaseRecoveryGate(_ =>
        {
            if (Interlocked.Increment(ref calls) == 1)
                throw new InvalidOperationException("Synthetic initialization failure");
            return Task.CompletedTask;
        }, clock, CancellationToken.None, NullLogger.Instance, TestWait);

        Assert.False(await gate.EnsureReadyAsync(CancellationToken.None));
        Assert.False(gate.IsReady);
        Assert.False(await gate.EnsureReadyAsync(CancellationToken.None));
        Assert.Equal(1, calls);
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.True(await gate.EnsureReadyAsync(CancellationToken.None));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ObservedOutageInvalidatesReadinessAndRecoveryIsDemandDriven()
    {
        var calls = 0;
        var gate = new DatabaseRecoveryGate(_ =>
        {
            Interlocked.Increment(ref calls);
            return Task.CompletedTask;
        }, new ManualClock(), CancellationToken.None, NullLogger.Instance, TestWait);
        Assert.True(await gate.EnsureReadyAsync(CancellationToken.None));
        gate.MarkUnavailable();
        Assert.False(gate.IsReady);
        Assert.Equal(1, calls);
        Assert.True(await gate.EnsureReadyAsync(CancellationToken.None));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task VisitorCancellationDoesNotCancelSharedRecovery()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var visitor = new CancellationTokenSource();
        var gate = new DatabaseRecoveryGate(async ct =>
        {
            started.SetResult();
            await release.Task.WaitAsync(ct);
            ct.ThrowIfCancellationRequested();
        }, new ManualClock(), CancellationToken.None, NullLogger.Instance, TestWait);
        var first = gate.EnsureReadyAsync(visitor.Token);
        await started.Task.WaitAsync(TestWait);
        var second = gate.EnsureReadyAsync(CancellationToken.None);
        visitor.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await first; });
        release.SetResult();
        Assert.True(await second);
        Assert.True(gate.IsReady);
    }

    [Fact]
    public async Task TimedOutVisitorDoesNotCancelOrDuplicateRecovery()
    {
        var calls = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watchdog = new CancellationTokenSource(TestWait);
        // A zero-length visitor wait deterministically exercises the timeout path.
        var gate = new DatabaseRecoveryGate(async ct =>
        {
            Interlocked.Increment(ref calls);
            entered.SetResult();
            await release.Task.WaitAsync(ct);
            ct.ThrowIfCancellationRequested();
        }, new ManualClock(), CancellationToken.None, NullLogger.Instance, TimeSpan.Zero);

        try
        {
            Assert.False(await gate.EnsureReadyAsync(watchdog.Token));
            await entered.Task.WaitAsync(watchdog.Token);
            Assert.False(await gate.EnsureReadyAsync(watchdog.Token));
            Assert.False(gate.IsReady);
            Assert.Equal(1, Volatile.Read(ref calls));
        }
        finally { release.TrySetResult(); }

        // Observe only in-memory readiness, never start additional recovery work.
        while (!gate.IsReady)
            await Task.Delay(TimeSpan.FromMilliseconds(20), watchdog.Token);
        Assert.True(await gate.EnsureReadyAsync(watchdog.Token));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task StoppingHostDoesNotStartRecovery()
    {
        using var stopping = new CancellationTokenSource();
        stopping.Cancel();
        var gate = new DatabaseRecoveryGate(_ => throw new InvalidOperationException("Must not run"),
            new ManualClock(), stopping.Token, NullLogger.Instance, TestWait);
        Assert.False(await gate.EnsureReadyAsync(CancellationToken.None));
    }
}

using IskolarTunes.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

// A single process-wide gate. No periodic probes; callers trigger work only on demand.
public sealed class DatabaseRecoveryGate
{
    private readonly object _sync = new();
    private readonly Func<CancellationToken, Task> _recover;
    private readonly TimeProvider _clock;
    private readonly CancellationToken _stopping;
    private readonly ILogger _logger;
    private readonly TimeSpan _visitorWait;
    private Task? _attempt;
    private bool _ready;
    private int _failures;
    private DateTimeOffset _retryAt = DateTimeOffset.MinValue;

    public DatabaseRecoveryGate(Func<CancellationToken, Task> recover, TimeProvider clock,
        CancellationToken stopping, ILogger logger, TimeSpan? visitorWait = null)
    {
        _recover = recover;
        _clock = clock;
        _stopping = stopping;
        _logger = logger;
        // Default for requests without an explicit recovery budget.
        _visitorWait = visitorWait ?? TimeSpan.FromSeconds(3);
        if (_visitorWait < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(visitorWait));
    }

    public bool IsReady
    {
        get { lock (_sync) return _ready; }
    }

    public async Task<bool> EnsureReadyAsync(CancellationToken requestAborted, TimeSpan? wait = null)
    {
        requestAborted.ThrowIfCancellationRequested();
        Task attempt;
        lock (_sync)
        {
            if (_ready) return true;
            if (_stopping.IsCancellationRequested) return false;
            if (_attempt is null || _attempt.IsCompleted)
            {
                if (_clock.GetUtcNow() < _retryAt) return false;
                // Do not carry the initiating request's ambient context into shared work.
                if (ExecutionContext.IsFlowSuppressed())
                    _attempt = Task.Run(RunAttemptAsync);
                else
                {
                    using (ExecutionContext.SuppressFlow())
                        _attempt = Task.Run(RunAttemptAsync);
                }
            }
            attempt = _attempt;
        }

        // Keep the visitor's wait bounded. Disconnecting does not cancel shared recovery.
        try { await attempt.WaitAsync(wait ?? _visitorWait, requestAborted); }
        catch (TimeoutException) { }
        return IsReady;
    }

    public void MarkUnavailable()
    {
        lock (_sync)
        {
            if (!_ready) return;
            _ready = false;
            _retryAt = _clock.GetUtcNow();
        }
    }

    private async Task RunAttemptAsync()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stopping);
        var started = _clock.GetTimestamp();
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        try
        {
            await _recover(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            lock (_sync)
            {
                _ready = true;
                _failures = 0;
                _retryAt = DateTimeOffset.MinValue;
            }
            _logger.LogInformation("Azure database recovery succeeded in {ElapsedMs} ms.",
                _clock.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (Exception ex)
        {
            var transient = AzureSqlTransientError.IsTransient(ex) || ex is OperationCanceledException;
            int delay;
            lock (_sync)
            {
                _ready = false;
                _failures = Math.Min(_failures + 1, 6);
                delay = transient ? Math.Min(60, 5 * (1 << (_failures - 1))) : 60;
                _retryAt = _clock.GetUtcNow().AddSeconds(delay);
            }
            if (_stopping.IsCancellationRequested) return;
            // Log only controlled metadata here, not connection strings or request details.
            if (transient)
                _logger.LogWarning("Azure database temporarily unavailable after {ElapsedMs} ms ({Type}, SQL {SqlNumber}); next visitor may retry after {Delay}s.",
                    _clock.GetElapsedTime(started).TotalMilliseconds, ex.GetType().Name, AzureSqlTransientError.Number(ex), delay);
            else
                _logger.LogError("Azure database initialization failed ({Type}, SQL {SqlNumber}); investigate configuration/schema. Next attempt in {Delay}s.",
                    ex.GetType().Name, AzureSqlTransientError.Number(ex), delay);
        }
    }
}

public static class AzureSqlTransientError
{
    // EF can wrap SqlException in InvalidOperationException or DbUpdateException.
    // Do not classify invalid credentials, missing schema or permission errors as transient.
    public static bool IsTransient(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is SqlException sql)
                foreach (SqlError error in sql.Errors)
                    if (error.Number is 40613 or 40197 or 40501 or 10928 or 10929
                        or 49918 or 49919 or 49920 or -2 or 64 or 233 or 10053 or 10054 or 10060)
                        return true;
        return false;
    }

    public static int? Number(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is SqlException sql) return sql.Number;
        return null;
    }
}

public sealed class AzureDatabaseRecovery
{
    private readonly IServiceScopeFactory _scopes;
    private readonly DatabaseRecoveryGate _gate;
    private readonly ILogger _logger;
    private readonly TimeProvider _clock;
    // Accessed only by the gate's single recovery operation.
    private bool _seeded;

    public AzureDatabaseRecovery(IServiceScopeFactory scopes, TimeProvider clock,
        IHostApplicationLifetime lifetime, ILogger<AzureDatabaseRecovery> logger)
    {
        _scopes = scopes;
        _logger = logger;
        _clock = clock;
        _gate = new DatabaseRecoveryGate(RecoverAsync, clock, lifetime.ApplicationStopping, logger);
    }

    public bool IsReady => _gate.IsReady;
    public Task<bool> EnsureReadyAsync(CancellationToken ct, bool extendedWait = false) =>
        _gate.EnsureReadyAsync(ct, extendedWait ? TimeSpan.FromSeconds(70) : null);
    public void MarkUnavailable() => _gate.MarkUnavailable();
    public Task<bool> StartRecoveryAsync() => _gate.EnsureReadyAsync(CancellationToken.None, TimeSpan.Zero);

    private async Task RecoverAsync(CancellationToken ct)
    {
        // New EF scope on every attempt; never reuse a failed request's tracked entities.
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await RecoveryPolicy.OpenAsync(token => db.Database.OpenConnectionAsync(token), ct, _logger, _clock);
        try
        {
            if (!_seeded)
            {
                await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(ct);
                _seeded = true;
            }
            else
            {
                // Only probe after an observed outage, never on a periodic schedule.
                await using var command = db.Database.GetDbConnection().CreateCommand();
                command.CommandText = "SELECT 1";
                command.CommandTimeout = 10;
                await command.ExecuteScalarAsync(ct);
            }
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}

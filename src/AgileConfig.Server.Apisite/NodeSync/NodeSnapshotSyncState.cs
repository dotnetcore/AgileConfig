using System;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Outcome of the last attempt to bring this node's snapshot up to date: a sync from the management node on a
///     service node, a build from the database on the management node. Reported as metrics.
/// </summary>
public sealed class NodeSnapshotSyncState(TimeProvider timeProvider)
{
    private readonly object _lock = new();
    private DateTimeOffset? _lastAttemptAt;
    private bool? _lastSucceeded;
    private DateTimeOffset? _lastSuccessAt;

    public DateTimeOffset? LastAttemptAt
    {
        get
        {
            lock (_lock) return _lastAttemptAt;
        }
    }

    /// <summary>
    ///     Null until the first attempt finishes.
    /// </summary>
    public bool? LastSucceeded
    {
        get
        {
            lock (_lock) return _lastSucceeded;
        }
    }

    public DateTimeOffset? LastSuccessAt
    {
        get
        {
            lock (_lock) return _lastSuccessAt;
        }
    }

    public void Succeeded()
    {
        var now = timeProvider.GetUtcNow();
        lock (_lock)
        {
            _lastAttemptAt = now;
            _lastSucceeded = true;
            _lastSuccessAt = now;
        }
    }

    public void Failed()
    {
        var now = timeProvider.GetUtcNow();
        lock (_lock)
        {
            _lastAttemptAt = now;
            _lastSucceeded = false;
        }
    }
}

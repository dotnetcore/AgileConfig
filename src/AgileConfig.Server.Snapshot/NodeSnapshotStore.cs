namespace AgileConfig.Server.Snapshot;

/// <summary>
///     Thrown when client data is requested and the node cannot serve it from its snapshot.
/// </summary>
public sealed class NodeSnapshotUnavailableException(string message) : Exception(message);

/// <summary>
///     Holds the snapshot that serves configuration reads, client authentication and version checks.
/// </summary>
public interface INodeSnapshotStore
{
    NodeSnapshot? Current { get; }
    bool IsReady { get; }

    /// <summary>
    ///     Completes when the first snapshot has been loaded.
    /// </summary>
    Task Ready { get; }

    NodeSnapshot GetRequired();

    /// <summary>
    ///     Replaces the snapshot and returns the entries that changed. Nothing is reported for the first snapshot.
    /// </summary>
    IReadOnlyList<NodeSnapshotEntryKey> Swap(NodeSnapshot snapshot);
}

public sealed class NodeSnapshotStore : INodeSnapshotStore
{
    private readonly Lock _lock = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile NodeSnapshot? _current;

    public NodeSnapshot? Current => _current;
    public bool IsReady => _current != null;
    public Task Ready => _ready.Task;

    public NodeSnapshot GetRequired()
    {
        return _current ??
               throw new NodeSnapshotUnavailableException("The node has no configuration snapshot yet.");
    }

    public IReadOnlyList<NodeSnapshotEntryKey> Swap(NodeSnapshot snapshot)
    {
        lock (_lock)
        {
            var previous = _current;
            _current = snapshot;
            _ready.TrySetResult();
            return previous == null ? [] : snapshot.ChangedSince(previous);
        }
    }
}

/// <summary>
///     Brings the snapshot up to date with the database after a change.
/// </summary>
public interface INodeSnapshotRefresher
{
    /// <summary>
    ///     Refreshes the snapshot. Pass the application and environment whose published configuration changed.
    ///     A failed refresh is logged and retried by the periodic check; it does not throw.
    /// </summary>
    Task RefreshAsync(string? appId = null, string? env = null, CancellationToken cancellationToken = default);
}

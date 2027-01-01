using System;
using System.Globalization;
using System.IO;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     When a service node last confirmed its snapshot with the management node. Saved next to the snapshot so the
///     age of a snapshot served after a restart is still known.
/// </summary>
public sealed class NodeSyncStatus(
    NodeSyncOptions options,
    string directory,
    TimeProvider timeProvider,
    ILogger<NodeSyncStatus> logger)
{
    private const string FileName = "last-sync";
    private readonly object _lock = new();
    private DateTimeOffset? _lastConfirmed;
    private bool _staleLogged;

    public DateTimeOffset? LastConfirmed
    {
        get
        {
            lock (_lock)
            {
                return _lastConfirmed;
            }
        }
    }

    /// <summary>
    ///     True when <c>node:snapshotMaxStaleSeconds</c> is set and the snapshot has not been confirmed for longer.
    /// </summary>
    public bool IsStale
    {
        get
        {
            if (options.MaxStale <= TimeSpan.Zero) return false;

            lock (_lock)
            {
                var stale = _lastConfirmed == null ||
                            timeProvider.GetUtcNow() - _lastConfirmed.Value > options.MaxStale;
                if (stale && !_staleLogged)
                    logger.LogWarning(
                        "The configuration snapshot was last confirmed with the management node at {LastConfirmed}, more than {Seconds} seconds ago; client reads are refused until it is confirmed again.",
                        _lastConfirmed, options.MaxStale.TotalSeconds);
                _staleLogged = stale;
                return stale;
            }
        }
    }

    private string FilePath => Path.Combine(directory, FileName);

    public void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            if (DateTimeOffset.TryParse(File.ReadAllText(FilePath).Trim(), CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var value))
                lock (_lock)
                {
                    _lastConfirmed = value;
                }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "{File} could not be read.", FilePath);
        }
    }

    /// <summary>
    ///     Records that the snapshot this node serves is the management node's current one.
    /// </summary>
    public void Confirmed()
    {
        var now = timeProvider.GetUtcNow();
        bool wasStale;
        lock (_lock)
        {
            _lastConfirmed = now;
            wasStale = _staleLogged;
            _staleLogged = false;
        }

        if (wasStale)
            logger.LogInformation(
                "The configuration snapshot was confirmed with the management node again; client reads are served.");

        try
        {
            Directory.CreateDirectory(directory);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, now.ToString("O", CultureInfo.InvariantCulture));
            File.Move(temp, FilePath, true);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "{File} could not be written.", FilePath);
        }
    }
}

/// <summary>
///     Id of this node: <c>node:id</c> when it is configured; otherwise an id generated on first start and kept in
///     the <c>node-id</c> file of the snapshot directory.
/// </summary>
public sealed class NodeIdentity
{
    private const string FileName = "node-id";
    private readonly Lazy<string> _id;

    public NodeIdentity(NodeSyncOptions options, NodeSnapshotFileStore files, ILogger<NodeIdentity> logger)
    {
        _id = new Lazy<string>(() => options.NodeId ?? LoadOrCreate(files.Directory, logger));
    }

    public string NodeId => _id.Value;

    public static string LoadOrCreate(string directory, ILogger logger)
    {
        var path = Path.Combine(directory, FileName);
        try
        {
            if (File.Exists(path))
            {
                var existing = File.ReadAllText(path).Trim();
                if (NodeSyncOptions.IsValidNodeId(existing)) return existing;
                if (existing.Length > 0)
                    logger.LogWarning("{File} does not hold a valid node id; creating a new node id.", path);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "{File} could not be read; creating a new node id.", path);
        }

        var id = Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, id);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "{File} could not be written; the node id {NodeId} lasts until restart.",
                path, id);
        }

        return id;
    }
}

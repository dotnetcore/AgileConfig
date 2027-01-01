using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     A service node connected to the management node's node channel.
/// </summary>
/// <param name="LastHeartbeatAt">When the last message of any type was received from the node.</param>
public sealed record ConnectedServiceNode(
    string ConnectionId,
    string NodeId,
    string SnapshotVersion,
    int ClientCount,
    string RemoteIp,
    DateTimeOffset ConnectedAt,
    DateTimeOffset? LastReportAt,
    DateTimeOffset LastHeartbeatAt);

public enum NodeRequestFailure
{
    /// <summary>No connected service node has this id.</summary>
    NotConnected,

    /// <summary>The node disconnected before answering, or the request could not be sent.</summary>
    Disconnected,

    /// <summary>The node did not answer within <see cref="NodeSyncHub.RequestTimeout" />.</summary>
    TimedOut
}

public sealed class NodeRequestException(NodeRequestFailure failure, string nodeId, Exception innerException = null)
    : Exception($"Request to service node {nodeId} failed: {failure}.", innerException)
{
    public NodeRequestFailure Failure { get; } = failure;
}

/// <summary>
///     Management node side of the node channel: the connected service nodes, change notifications to them and
///     requests about their clients. Kept in memory only.
/// </summary>
/// <remarks>
///     Each node id is held by one service node process at a time. A connection of the same process (same instance
///     id) replaces the older one, as after a reconnect. A connection of another process with the same id is refused
///     while the node holding it is still heard from; once that node has been silent for <see cref="StaleAfter" />
///     its connection is considered dead and dropped, so a restarted node gets its id back.
/// </remarks>
public sealed class NodeSyncHub(ILogger<NodeSyncHub> logger)
{
    private readonly ConcurrentDictionary<string, Connection> _connections = new();
    private readonly Lock _identifyLock = new();
    private long _sequence;

    /// <summary>How long <see cref="RequestAsync" /> waits for the service node to answer.</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     How long a service node may be silent before another process may take over its node id. Service nodes
    ///     report every <see cref="NodeSyncOptions.HeartbeatInterval" />.
    /// </summary>
    public TimeSpan StaleAfter { get; set; } = NodeSyncOptions.HeartbeatInterval * 3;

    /// <summary>
    ///     Service nodes that have identified themselves. When a node reconnects before its old connection is
    ///     noticed as closed, only the newest connection is listed.
    /// </summary>
    public IReadOnlyList<ConnectedServiceNode> Nodes => Identified().Select(x => x.Info).ToList();

    internal Connection Add(WebSocket socket, string remoteIp)
    {
        var now = DateTimeOffset.UtcNow;
        var connection = new Connection(socket, Interlocked.Increment(ref _sequence),
            new ConnectedServiceNode(Guid.NewGuid().ToString("N"), null, null, 0, remoteIp, now, null, now));
        _connections[connection.Info.ConnectionId] = connection;
        return connection;
    }

    internal void Remove(Connection connection)
    {
        connection.Close();
        if (_connections.TryRemove(connection.Info.ConnectionId, out _) && connection.Info.NodeId != null)
            logger.LogInformation("Service node {NodeId} ({RemoteIp}) disconnected from the node channel.",
                connection.Info.NodeId, connection.Info.RemoteIp);

        foreach (var pending in connection.Pending)
            if (connection.Pending.TryRemove(pending.Key, out var request))
                request.TrySetException(new NodeRequestException(NodeRequestFailure.Disconnected,
                    connection.Info.NodeId));
    }

    /// <summary>Records that a message arrived from the node.</summary>
    internal void Touch(Connection connection)
    {
        connection.Info = connection.Info with { LastHeartbeatAt = DateTimeOffset.UtcNow };
    }

    /// <summary>
    ///     Records a report of the node. Returns why the node is refused, or null when the report is accepted.
    /// </summary>
    /// <param name="connection">Connection the report arrived on.</param>
    /// <param name="report">The report.</param>
    /// <param name="localNodeId">Id of the management node, which no service node may use.</param>
    internal string Report(Connection connection, NodeSyncMessage report, string localNodeId)
    {
        var now = DateTimeOffset.UtcNow;
        ConnectedServiceNode previous;
        List<Connection> replaced;
        lock (_identifyLock)
        {
            previous = connection.Info;
            var refusal = Refusal(connection, report, localNodeId, now, out replaced);
            if (refusal != null)
            {
                logger.LogError("Refused service node {NodeId} ({RemoteIp}) on the node channel: {Reason}",
                    report.NodeId, previous.RemoteIp, refusal);
                return refusal;
            }

            connection.InstanceId = report.InstanceId;
            connection.Info = previous with
            {
                NodeId = report.NodeId,
                SnapshotVersion = report.Version,
                ClientCount = report.ClientCount,
                LastReportAt = now,
                LastHeartbeatAt = now
            };
        }

        foreach (var stale in replaced)
        {
            logger.LogWarning(
                "Service node {NodeId} ({RemoteIp}) connected as a new instance; its earlier connection from {StaleRemoteIp}, silent since {LastHeartbeatAt}, is dropped.",
                report.NodeId, previous.RemoteIp, stale.Info.RemoteIp, stale.Info.LastHeartbeatAt);
            stale.Socket.Abort();
        }

        if (previous.NodeId == null)
            logger.LogInformation("Service node {NodeId} ({RemoteIp}) connected to the node channel.", report.NodeId,
                previous.RemoteIp);
        return null;
    }

    private string Refusal(Connection connection, NodeSyncMessage report, string localNodeId, DateTimeOffset now,
        out List<Connection> replaced)
    {
        replaced = [];
        var nodeId = report.NodeId;
        if (!NodeSyncOptions.IsValidNodeId(nodeId)) return $"'{nodeId}' is not a valid node id.";
        if (string.IsNullOrEmpty(report.InstanceId)) return "The report has no instance id.";
        if (nodeId == localNodeId)
            return
                $"node id '{nodeId}' is the management node's own id. Give the service node another node:id.";
        if (connection.Info.NodeId != null &&
            (connection.Info.NodeId != nodeId || connection.InstanceId != report.InstanceId))
            return
                $"The node reported as '{nodeId}' on a channel opened as '{connection.Info.NodeId}'; a node keeps its id until it reconnects.";

        foreach (var other in _connections.Values)
        {
            if (other == connection || other.IsClosed || other.Info.NodeId != nodeId ||
                other.InstanceId == report.InstanceId) continue;

            if (now - other.Info.LastHeartbeatAt <= StaleAfter)
            {
                replaced.Clear();
                return
                    $"node id '{nodeId}' is already used by another service node, connected from {other.Info.RemoteIp} since {other.Info.ConnectedAt:O}. Give every service node its own node:id. A restarted node gets its id back once its old connection has been silent for {StaleAfter.TotalSeconds:0} seconds.";
            }

            replaced.Add(other);
        }

        return null;
    }

    internal void Respond(Connection connection, NodeSyncMessage response)
    {
        if (response.RequestId != null && connection.Pending.TryRemove(response.RequestId, out var request))
            request.TrySetResult(response);
    }

    internal Task SendAsync(Connection connection, NodeSyncMessage message, CancellationToken cancellationToken)
    {
        return NodeSyncChannel.SendAsync(connection.Socket, connection.SendLock, message, cancellationToken);
    }

    /// <summary>
    ///     Sends a request to the service node and waits for its response. Throws
    ///     <see cref="NodeRequestException" /> when the node is not connected, disconnects or does not answer in
    ///     time.
    /// </summary>
    public async Task<NodeSyncMessage> RequestAsync(string nodeId, NodeSyncMessage request,
        CancellationToken cancellationToken = default)
    {
        var connection = Find(nodeId) ??
                         throw new NodeRequestException(NodeRequestFailure.NotConnected, nodeId);

        request.Type = NodeSyncMessage.RequestType;
        request.RequestId = Guid.NewGuid().ToString("N");
        var response = new TaskCompletionSource<NodeSyncMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Pending[request.RequestId] = response;
        try
        {
            // Remove may have run before the request was registered.
            if (connection.IsClosed)
                throw new NodeRequestException(NodeRequestFailure.Disconnected, nodeId);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            try
            {
                await SendAsync(connection, request, timeout.Token);
                return await response.Task.WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new NodeRequestException(NodeRequestFailure.TimedOut, nodeId);
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or NodeRequestException))
            {
                throw new NodeRequestException(NodeRequestFailure.Disconnected, nodeId, exception);
            }
        }
        finally
        {
            connection.Pending.TryRemove(request.RequestId, out _);
        }
    }

    /// <summary>
    ///     Tells every connected service node that a new snapshot version is available. A node that cannot be
    ///     reached is disconnected; it catches up through its periodic check and when it reconnects.
    /// </summary>
    public Task NotifyAsync(string version)
    {
        return BroadcastAsync(new NodeSyncMessage { Type = NodeSyncMessage.SnapshotType, Version = version },
            $"snapshot {version}");
    }

    /// <summary>
    ///     Tells every connected service node that the service list may have changed, so it refreshes its copy and
    ///     then tells its clients to reload. A node that cannot be reached is disconnected; it refreshes its copy
    ///     when it reconnects and with its periodic check.
    /// </summary>
    public Task NotifyRegistryAsync()
    {
        return BroadcastAsync(new NodeSyncMessage { Type = NodeSyncMessage.RegistryType }, "a service list change");
    }

    private async Task BroadcastAsync(NodeSyncMessage message, string description)
    {
        await Task.WhenAll(_connections.Values.Select(async connection =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await SendAsync(connection, message, timeout.Token);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Service node {NodeId} ({RemoteIp}) could not be notified of {Change}.",
                    connection.Info.NodeId, connection.Info.RemoteIp, description);
                connection.Socket.Abort();
            }
        }));
    }

    private Connection Find(string nodeId)
    {
        return nodeId == null ? null : Identified().FirstOrDefault(x => x.Info.NodeId == nodeId);
    }

    private IEnumerable<Connection> Identified()
    {
        return _connections.Values
            .Where(x => x.Info.NodeId != null)
            .GroupBy(x => x.Info.NodeId)
            .Select(x => x.MaxBy(connection => connection.Sequence));
    }

    internal sealed class Connection(WebSocket socket, long sequence, ConnectedServiceNode info)
    {
        private ConnectedServiceNode _info = info;
        private int _closed;

        public WebSocket Socket { get; } = socket;
        public SemaphoreSlim SendLock { get; } = new(1, 1);

        /// <summary>Order in which connections were accepted; the newest wins for a node id.</summary>
        public long Sequence { get; } = sequence;

        /// <summary>Instance id of the service node process, set by its first accepted report.</summary>
        public string InstanceId { get; set; }

        public ConcurrentDictionary<string, TaskCompletionSource<NodeSyncMessage>> Pending { get; } = new();

        public bool IsClosed => Volatile.Read(ref _closed) == 1;

        public ConnectedServiceNode Info
        {
            get => Volatile.Read(ref _info);
            set => Volatile.Write(ref _info, value);
        }

        public void Close()
        {
            Interlocked.Exchange(ref _closed, 1);
        }
    }
}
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
public sealed record ConnectedServiceNode(
    string ConnectionId,
    string NodeId,
    string SnapshotVersion,
    int ClientCount,
    string RemoteIp,
    DateTimeOffset ConnectedAt,
    DateTimeOffset? LastReportAt);

/// <summary>
///     Management node side of the node channel: the connected service nodes and change notifications to them.
///     Kept in memory only.
/// </summary>
public sealed class NodeSyncHub(ILogger<NodeSyncHub> logger)
{
    private readonly ConcurrentDictionary<string, Connection> _connections = new();

    public IReadOnlyList<ConnectedServiceNode> Nodes => _connections.Values.Select(x => x.Info).ToList();

    internal Connection Add(WebSocket socket, string remoteIp)
    {
        var connection = new Connection(socket, new ConnectedServiceNode(Guid.NewGuid().ToString("N"), null, null, 0,
            remoteIp, DateTimeOffset.UtcNow, null));
        _connections[connection.Info.ConnectionId] = connection;
        return connection;
    }

    internal void Remove(Connection connection)
    {
        if (_connections.TryRemove(connection.Info.ConnectionId, out _))
            logger.LogInformation("Service node {NodeId} ({RemoteIp}) disconnected from the node channel.",
                connection.Info.NodeId, connection.Info.RemoteIp);
    }

    internal void Report(Connection connection, NodeSyncMessage report)
    {
        var previous = connection.Info;
        connection.Info = previous with
        {
            NodeId = report.NodeId,
            SnapshotVersion = report.Version,
            ClientCount = report.ClientCount,
            LastReportAt = DateTimeOffset.UtcNow
        };
        if (previous.NodeId != report.NodeId)
            logger.LogInformation("Service node {NodeId} ({RemoteIp}) connected to the node channel.", report.NodeId,
                previous.RemoteIp);
    }

    internal Task SendAsync(Connection connection, NodeSyncMessage message, CancellationToken cancellationToken)
    {
        return NodeSyncChannel.SendAsync(connection.Socket, connection.SendLock, message, cancellationToken);
    }

    /// <summary>
    ///     Tells every connected service node that a new snapshot version is available. A node that cannot be
    ///     reached is disconnected; it catches up through its periodic check and when it reconnects.
    /// </summary>
    public async Task NotifyAsync(string version)
    {
        var message = new NodeSyncMessage { Type = NodeSyncMessage.SnapshotType, Version = version };
        await Task.WhenAll(_connections.Values.Select(async connection =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await SendAsync(connection, message, timeout.Token);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Service node {NodeId} ({RemoteIp}) could not be notified of snapshot {Version}.",
                    connection.Info.NodeId, connection.Info.RemoteIp, version);
                connection.Socket.Abort();
            }
        }));
    }

    internal sealed class Connection(WebSocket socket, ConnectedServiceNode info)
    {
        private ConnectedServiceNode _info = info;

        public WebSocket Socket { get; } = socket;
        public SemaphoreSlim SendLock { get; } = new(1, 1);

        public ConnectedServiceNode Info
        {
            get => Volatile.Read(ref _info);
            set => Volatile.Write(ref _info, value);
        }
    }
}

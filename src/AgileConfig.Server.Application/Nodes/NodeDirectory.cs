using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.IService;

namespace AgileConfig.Server.Application;

public static class NodeRoles
{
    /// <summary>The node that owns the database; the one answering this request.</summary>
    public const string Management = "management";

    /// <summary>A node that syncs the snapshot from the management node and only serves clients.</summary>
    public const string Service = "service";
}

/// <summary>
///     A node as seen by the management node. Service nodes are listed while their node channel is connected.
/// </summary>
/// <param name="Address">Remote address the service node connected from; null for the management node.</param>
/// <param name="LastHeartbeatAt">Last message received over the node channel; null for the management node.</param>
/// <param name="SnapshotGeneratedAt">
///     When the management node generated its current snapshot; null for service nodes, which report only the version.
/// </param>
/// <param name="SnapshotFile">File name of the management node's current snapshot; null for service nodes.</param>
public sealed record NodeInfo(
    string Id,
    string Role,
    string Address,
    string SnapshotVersion,
    int ClientCount,
    DateTimeOffset? ConnectedAt,
    DateTimeOffset? LastHeartbeatAt,
    DateTimeOffset? LastReportAt,
    bool Online,
    DateTimeOffset? SnapshotGeneratedAt = null,
    string SnapshotFile = null);

/// <summary>
///     Which clients of a node an action is for: one client, the clients of an app in an environment, or all.
/// </summary>
public sealed record NodeClientTarget(string ClientId, string AppId, string Env)
{
    public static NodeClientTarget All { get; } = new(null, null, null);

    public static NodeClientTarget Client(string clientId)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientId);
        return new NodeClientTarget(clientId, null, null);
    }

    public static NodeClientTarget App(string appId, string env)
    {
        return new NodeClientTarget(null, appId, env);
    }
}

public enum NodeOperationError
{
    None,

    /// <summary>No node with this id is connected.</summary>
    NodeNotFound,

    /// <summary>The node has no connected client with this id.</summary>
    ClientNotFound,

    /// <summary>The node disconnected or could not be sent the request.</summary>
    NodeUnavailable,

    /// <summary>The node did not answer in time.</summary>
    TimedOut,

    /// <summary>The node answered with an error.</summary>
    Failed
}

public sealed record NodeOperationResult(NodeOperationError Error)
{
    public static NodeOperationResult Success { get; } = new(NodeOperationError.None);

    public bool Succeeded => Error == NodeOperationError.None;
}

public sealed record NodeOperationResult<T>(T Value, NodeOperationError Error)
{
    public bool Succeeded => Error == NodeOperationError.None;

    public static NodeOperationResult<T> Success(T value)
    {
        return new NodeOperationResult<T>(value, NodeOperationError.None);
    }

    public static NodeOperationResult<T> Failure(NodeOperationError error)
    {
        return new NodeOperationResult<T>(default, error);
    }
}

/// <summary>
///     The management node and the service nodes connected to it, and the configuration clients on each of them.
///     Requests to a service node go over its node channel.
/// </summary>
public interface INodeDirectory
{
    /// <summary>The management node first, then the connected service nodes.</summary>
    IReadOnlyList<NodeInfo> GetNodes();

    /// <summary>The node with this id, or null when it is not connected.</summary>
    NodeInfo GetNode(string nodeId);

    /// <summary>The clients connected to the node; <see cref="ClientInfo.Address" /> is the node id.</summary>
    Task<NodeOperationResult<IReadOnlyList<ClientInfo>>> GetClientsAsync(string nodeId,
        CancellationToken cancellationToken = default);

    Task<NodeOperationResult> SendActionAsync(string nodeId, NodeClientTarget target, WebsocketAction action,
        CancellationToken cancellationToken = default);
}

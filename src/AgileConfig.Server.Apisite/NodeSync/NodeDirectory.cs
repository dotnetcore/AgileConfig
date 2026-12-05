using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Application;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Management node view of the nodes: itself, with its clients in process, and the service nodes connected to
///     its node channel, whose clients are reached with node channel requests.
/// </summary>
public sealed class NodeDirectory : INodeDirectory
{
    private readonly IWebsocketCollection _clients;
    private readonly NodeSyncHub _hub;
    private readonly Lazy<string> _localId;
    private readonly INodeSnapshotStore _store;

    public NodeDirectory(NodeSyncHub hub, IWebsocketCollection clients, INodeSnapshotStore store,
        NodeSnapshotFileStore files, ILogger<NodeDirectory> logger)
    {
        _hub = hub;
        _clients = clients;
        _store = store;
        _localId = new Lazy<string>(() => NodeIdentity.LoadOrCreate(files.Directory, logger));
    }

    /// <summary>Id of the management node, kept in its snapshot directory like a service node's.</summary>
    public string LocalNodeId => _localId.Value;

    public IReadOnlyList<NodeInfo> GetNodes()
    {
        var nodes = new List<NodeInfo> { Local() };
        nodes.AddRange(_hub.Nodes.OrderBy(x => x.NodeId, StringComparer.Ordinal).Select(ToInfo));
        return nodes;
    }

    public NodeInfo GetNode(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId)) return null;
        if (nodeId == LocalNodeId) return Local();
        return _hub.Nodes.Where(x => x.NodeId == nodeId).Select(ToInfo).FirstOrDefault();
    }

    public async Task<NodeOperationResult<IReadOnlyList<ClientInfo>>> GetClientsAsync(string nodeId,
        CancellationToken cancellationToken = default)
    {
        if (nodeId == LocalNodeId)
            return NodeOperationResult<IReadOnlyList<ClientInfo>>.Success(_clients.Report().Infos
                .Select(x => WithNode(x, nodeId)).ToList());

        var result = new List<ClientInfo>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string after = null;
        try
        {
            while (true)
            {
                var response = await _hub.RequestAsync(nodeId, new NodeSyncMessage
                {
                    Command = NodeSyncMessage.ClientsCommand,
                    After = after
                }, cancellationToken);
                if (!response.Success)
                    return NodeOperationResult<IReadOnlyList<ClientInfo>>.Failure(NodeOperationError.Failed);

                foreach (var client in response.Clients ?? [])
                    if (client?.Id != null && seen.Add(client.Id))
                        result.Add(WithNode(client, nodeId));

                // Pages are in id order; a cursor that does not move forward would never end.
                if (response.Next == null ||
                    (after != null && string.CompareOrdinal(response.Next, after) <= 0)) break;
                after = response.Next;
            }
        }
        catch (NodeRequestException exception)
        {
            return NodeOperationResult<IReadOnlyList<ClientInfo>>.Failure(ToError(exception.Failure));
        }

        return NodeOperationResult<IReadOnlyList<ClientInfo>>.Success(result);
    }

    public async Task<NodeOperationResult> SendActionAsync(string nodeId, NodeClientTarget target,
        WebsocketAction action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(action);

        if (nodeId == LocalNodeId)
            return ToResult(await NodeClientRequests.ExecuteAsync(_clients, target.ClientId, target.AppId,
                target.Env, action));

        try
        {
            var response = await _hub.RequestAsync(nodeId, new NodeSyncMessage
            {
                Command = NodeSyncMessage.ActionCommand,
                ClientId = target.ClientId,
                AppId = target.AppId,
                Env = target.Env,
                Action = action
            }, cancellationToken);
            return response.Success ? NodeOperationResult.Success : ToResult(response.Error ?? "failed");
        }
        catch (NodeRequestException exception)
        {
            return new NodeOperationResult(ToError(exception.Failure));
        }
    }

    private NodeInfo Local()
    {
        return new NodeInfo(LocalNodeId, NodeRoles.Management, null, _store.Current?.Version, _clients.Count,
            null, null, null, true);
    }

    private static NodeInfo ToInfo(ConnectedServiceNode node)
    {
        return new NodeInfo(node.NodeId, NodeRoles.Service, node.RemoteIp, node.SnapshotVersion, node.ClientCount,
            node.ConnectedAt, node.LastHeartbeatAt, node.LastReportAt, true);
    }

    private static ClientInfo WithNode(ClientInfo client, string nodeId)
    {
        client.Address = nodeId;
        return client;
    }

    private static NodeOperationResult ToResult(string error)
    {
        return error switch
        {
            null => NodeOperationResult.Success,
            NodeSyncMessage.ClientNotFoundError => new NodeOperationResult(NodeOperationError.ClientNotFound),
            _ => new NodeOperationResult(NodeOperationError.Failed)
        };
    }

    private static NodeOperationError ToError(NodeRequestFailure failure)
    {
        return failure switch
        {
            NodeRequestFailure.NotConnected => NodeOperationError.NodeNotFound,
            NodeRequestFailure.TimedOut => NodeOperationError.TimedOut,
            _ => NodeOperationError.NodeUnavailable
        };
    }
}

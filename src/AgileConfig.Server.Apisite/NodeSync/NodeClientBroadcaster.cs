using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.IService;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Management node broadcaster for registry changes: sends the action to its own clients and, over the node
///     channel, to the clients of every connected service node, which forward their registry requests to this node.
/// </summary>
public sealed class NodeClientBroadcaster(IWebsocketCollection clients, NodeSyncHub hub,
    ILogger<NodeClientBroadcaster> logger) : IClientBroadcaster
{
    public void SendActionToAll(WebsocketAction action)
    {
        clients.SendActionToAll(action);
        foreach (var node in hub.Nodes) _ = SendToNodeAsync(node.NodeId, action);
    }

    private async Task SendToNodeAsync(string nodeId, WebsocketAction action)
    {
        try
        {
            var response = await hub.RequestAsync(nodeId, new NodeSyncMessage
            {
                Command = NodeSyncMessage.ActionCommand,
                Action = action
            });
            if (!response.Success)
                logger.LogWarning("Service node {NodeId} could not send {Module}:{Action} to its clients: {Error}",
                    nodeId, action.Module, action.Action, response.Error);
        }
        catch (NodeRequestException exception)
        {
            logger.LogWarning("Service node {NodeId} could not be asked to send {Module}:{Action} to its clients: {Failure}",
                nodeId, action.Module, action.Action, exception.Failure);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.IService;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Answers node channel requests about the clients connected to a node. Runs on the service node for requests
///     from the management node, and in process for the management node's own clients.
/// </summary>
public static class NodeClientRequests
{
    /// <summary>
    ///     Serialized size a page of clients is filled up to. Half the node channel's message limit leaves room for
    ///     the envelope.
    /// </summary>
    public const int PageBudgetBytes = NodeSyncChannel.MaxMessageBytes / 2;

    /// <summary>
    ///     A client's text fields come from its connection request. When one client alone would not fit in a page,
    ///     its text fields are cut to this many characters, so no response can exceed the message limit.
    /// </summary>
    public const int OversizedFieldLength = 256;

    public static async Task<NodeSyncMessage> HandleAsync(IWebsocketCollection clients, NodeSyncMessage request)
    {
        var response = new NodeSyncMessage
        {
            Type = NodeSyncMessage.ResponseType,
            RequestId = request.RequestId,
            Command = request.Command
        };

        switch (request.Command)
        {
            case NodeSyncMessage.ClientsCommand:
                var (page, next) = Page(clients.Report().Infos, request.After, PageBudgetBytes);
                response.Success = true;
                response.Clients = page;
                response.Next = next;
                break;
            case NodeSyncMessage.ActionCommand when request.Action != null:
                response.Error = await ExecuteAsync(clients, request.ClientId, request.AppId, request.Env,
                    request.Action);
                response.Success = response.Error == null;
                break;
            default:
                response.Error = NodeSyncMessage.BadRequestError;
                break;
        }

        return response;
    }

    /// <summary>
    ///     The clients after <paramref name="after" /> in id order, as many as fit in <paramref name="budgetBytes" />
    ///     but at least one. <c>next</c> is the cursor for the following page, or null when this is the last one.
    /// </summary>
    public static (List<ClientInfo> Page, string Next) Page(IEnumerable<ClientInfo> clients, string after,
        int budgetBytes)
    {
        var remaining = clients
            .Where(x => after == null || string.CompareOrdinal(x.Id, after) > 0)
            .OrderBy(x => x.Id, StringComparer.Ordinal)
            .ToList();

        var page = new List<ClientInfo>();
        var size = 0;
        foreach (var client in remaining)
        {
            var item = client;
            var itemSize = Size(item);
            if (itemSize > budgetBytes)
            {
                item = Shorten(item);
                itemSize = Size(item);
            }

            if (page.Count > 0 && size + itemSize > budgetBytes) break;
            page.Add(item);
            size += itemSize;
        }

        return (page, page.Count < remaining.Count ? page[^1].Id : null);
    }

    private static int Size(ClientInfo client)
    {
        return JsonSerializer.SerializeToUtf8Bytes(client, NodeSyncChannel.JsonOptions).Length + 1;
    }

    private static ClientInfo Shorten(ClientInfo client)
    {
        return new ClientInfo
        {
            Id = client.Id,
            AppId = Cut(client.AppId),
            Address = Cut(client.Address),
            Tag = Cut(client.Tag),
            Name = Cut(client.Name),
            Ip = Cut(client.Ip),
            Env = Cut(client.Env),
            LastHeartbeatTime = client.LastHeartbeatTime,
            LastRefreshTime = client.LastRefreshTime
        };

        static string Cut(string value)
        {
            return value?.Length > OversizedFieldLength ? value[..OversizedFieldLength] : value;
        }
    }

    /// <summary>
    ///     Sends the action to one client, to the clients of an app in an environment, or to all clients. Returns an
    ///     error code, or null on success.
    /// </summary>
    public static async Task<string> ExecuteAsync(IWebsocketCollection clients, string clientId, string appId,
        string env, WebsocketAction action)
    {
        if (!string.IsNullOrEmpty(clientId))
        {
            var client = clients.Get(clientId);
            if (client?.Client is not { State: WebSocketState.Open }) return NodeSyncMessage.ClientNotFoundError;
            await clients.SendActionToOne(client, action);
            return null;
        }

        if (!string.IsNullOrEmpty(appId))
        {
            clients.SendActionToAppClients(appId, env, action);
            return null;
        }

        clients.SendActionToAll(action);
        return null;
    }
}

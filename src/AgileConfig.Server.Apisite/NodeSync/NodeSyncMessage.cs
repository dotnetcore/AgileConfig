using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.IService;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Message on the node channel. The management node sends <c>snapshot</c> with its current version; a service
///     node sends <c>report</c> with its id, instance id, snapshot version and number of connected clients. A
///     service node whose report cannot be accepted, for example because its id is already in use, gets
///     <c>refused</c> with the reason in <see cref="Error" /> and the channel is closed.
///     The management node sends <c>registry</c> when the service list may have changed; the service node then
///     refreshes its copy of the list from <c>/nodesync/registry</c>.
///     The management node also sends <c>request</c> messages about the service node's clients, which the service
///     node answers with a <c>response</c> carrying the same <see cref="RequestId" />.
/// </summary>
public sealed class NodeSyncMessage
{
    public const string SnapshotType = "snapshot";
    public const string RegistryType = "registry";
    public const string ReportType = "report";
    public const string RefusedType = "refused";
    public const string RequestType = "request";
    public const string ResponseType = "response";

    /// <summary>Lists clients ordered by id, one page per request starting after <see cref="After" />.</summary>
    public const string ClientsCommand = "clients";

    /// <summary>Sends <see cref="Action" /> to one client, the clients of an app and environment, or all clients.</summary>
    public const string ActionCommand = "action";

    public const string ClientNotFoundError = "client-not-found";
    public const string BadRequestError = "bad-request";

    public string Type { get; set; }
    public string Version { get; set; }
    public string NodeId { get; set; }

    /// <summary>
    ///     Generated each time a service node process starts. Tells a reconnect of the same node from another node
    ///     using the same id.
    /// </summary>
    public string InstanceId { get; set; }

    public int ClientCount { get; set; }

    public string RequestId { get; set; }
    public string Command { get; set; }
    public string ClientId { get; set; }
    public string AppId { get; set; }
    public string Env { get; set; }
    public WebsocketAction Action { get; set; }

    /// <summary>Paging cursor of a <c>clients</c> request: the last client id of the previous page.</summary>
    public string After { get; set; }

    public bool Success { get; set; }
    public string Error { get; set; }
    public List<ClientInfo> Clients { get; set; }

    /// <summary>Cursor for the next page of a <c>clients</c> response; null on the last page.</summary>
    public string Next { get; set; }
}

internal static class NodeSyncChannel
{
    public const int MaxMessageBytes = 64 * 1024;

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static async Task SendAsync(WebSocket socket, SemaphoreSlim sendLock, NodeSyncMessage message,
        CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        await sendLock.WaitAsync(cancellationToken);
        try
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancellationToken);
        }
        finally
        {
            sendLock.Release();
        }
    }

    /// <summary>
    ///     Reads the next text message. Returns null when the other side closes the channel.
    /// </summary>
    public static async Task<NodeSyncMessage> ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close) return null;

            message.Write(buffer, 0, result.Count);
            if (message.Length > MaxMessageBytes)
                throw new InvalidDataException("Node channel message is too large.");
            if (!result.EndOfMessage) continue;

            if (result.MessageType != WebSocketMessageType.Text)
            {
                message.SetLength(0);
                continue;
            }

            return JsonSerializer.Deserialize<NodeSyncMessage>(message.ToArray(), JsonOptions) ??
                   new NodeSyncMessage();
        }
    }

    public static async Task CloseQuietlyAsync(WebSocket socket)
    {
        try
        {
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
            }
        }
        catch
        {
            // The connection is going away anyway.
        }
    }
}

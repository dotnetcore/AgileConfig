using System;
using System.IO;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Message on the node channel. The management node sends <c>snapshot</c> with its current version; a service
///     node sends <c>report</c> with its id, snapshot version and number of connected clients.
/// </summary>
public sealed class NodeSyncMessage
{
    public const string SnapshotType = "snapshot";
    public const string ReportType = "report";

    public string Type { get; set; }
    public string Version { get; set; }
    public string NodeId { get; set; }
    public int ClientCount { get; set; }
}

internal static class NodeSyncChannel
{
    private const int MaxMessageBytes = 64 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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

using System;
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Common;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     How a service node reaches the management node. Replaced in tests to connect two in-memory hosts.
/// </summary>
public interface INodeSyncTransport
{
    Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken);

    Task<WebSocket> ConnectAsync(Uri uri, string token, CancellationToken cancellationToken);
}

public sealed class HttpNodeSyncTransport(IHttpClientFactory httpClientFactory, bool trustSsl) : INodeSyncTransport
{
    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return httpClientFactory.CreateClient(Global.DefaultHttpClientName).SendAsync(request, cancellationToken);
    }

    public async Task<WebSocket> ConnectAsync(Uri uri, string token, CancellationToken cancellationToken)
    {
        var socket = new ClientWebSocket();
        try
        {
            socket.Options.SetRequestHeader(NodeSyncOptions.TokenHeader, token);
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
            if (trustSsl) socket.Options.RemoteCertificateValidationCallback = (_, _, _, _) => true;
            await socket.ConnectAsync(uri, cancellationToken);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}

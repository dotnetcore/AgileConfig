using System;
using System.Globalization;
using System.Linq;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Models.Mapping;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Management node endpoints used by service nodes:
///     <c>GET /nodesync/snapshot</c> downloads the current snapshot (304 when the <c>If-None-Match</c> version is
///     current), <c>GET /nodesync/registry</c> the service list (same, with the service list version) and
///     <c>/nodesync/ws</c> is the node channel for change notifications and node reports.
///     Both require the node token; without a configured token the endpoints do not exist.
/// </summary>
public sealed class NodeSyncMiddleware(
    RequestDelegate next,
    NodeSyncOptions options,
    NodeSyncHub hub,
    NodeIdentity identity,
    INodeSnapshotStore store,
    IHostApplicationLifetime lifetime,
    ILogger<NodeSyncMiddleware> logger)
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(2);
    private readonly byte[] _tokenHash = options.Token == null ? null : Hash(options.Token);
    private SerializedSnapshot _serialized;

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/nodesync", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        if (_tokenHash == null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!IsAuthorized(context.Request))
        {
            logger.LogWarning("Rejected a node sync request from {RemoteIp}: wrong node token.",
                RemoteIp(context.Request));
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (context.Request.Path.Equals(NodeSyncOptions.SnapshotPath, StringComparison.OrdinalIgnoreCase) &&
            HttpMethods.IsGet(context.Request.Method))
            await SnapshotAsync(context);
        else if (context.Request.Path.Equals(NodeSyncOptions.RegistryPath, StringComparison.OrdinalIgnoreCase) &&
                 HttpMethods.IsGet(context.Request.Method))
            await RegistryAsync(context);
        else if (context.Request.Path.Equals(NodeSyncOptions.ChannelPath, StringComparison.OrdinalIgnoreCase))
            await ChannelAsync(context);
        else
            context.Response.StatusCode = StatusCodes.Status404NotFound;
    }

    private bool IsAuthorized(HttpRequest request)
    {
        var token = request.Headers[NodeSyncOptions.TokenHeader].ToString();
        return !string.IsNullOrEmpty(token) && CryptographicOperations.FixedTimeEquals(Hash(token), _tokenHash);
    }

    private async Task SnapshotAsync(HttpContext context)
    {
        var snapshot = store.Current;
        if (snapshot == null)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.RetryAfter =
                ((int)RetryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            return;
        }

        var etag = new EntityTagHeaderValue($"\"{snapshot.Version}\"");
        var response = context.Response.GetTypedHeaders();
        response.ETag = etag;
        var ifNoneMatch = context.Request.GetTypedHeaders().IfNoneMatch;
        if (ifNoneMatch.Any(x => x.Equals(EntityTagHeaderValue.Any) || x.Compare(etag, false)))
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        var serialized = _serialized;
        if (serialized?.Version != snapshot.Version)
        {
            serialized = new SerializedSnapshot(snapshot.Version, NodeSnapshotSerializer.Serialize(snapshot));
            _serialized = serialized;
        }

        context.Response.ContentType = "application/octet-stream";
        context.Response.ContentLength = serialized.Bytes.Length;
        await context.Response.Body.WriteAsync(serialized.Bytes, context.RequestAborted);
    }

    /// <summary>
    ///     The service list for the copy kept by service nodes, read from the database: the body of
    ///     <c>GET /api/registercenter/services</c> with its version as ETag (304 when <c>If-None-Match</c> matches).
    /// </summary>
    private async Task RegistryAsync(HttpContext context)
    {
        if (context.RequestServices.GetService<InitializationState>() is { IsReady: false })
        {
            RegistryUnavailable(context);
            return;
        }

        ServiceRegistryList list;
        try
        {
            var services = await context.RequestServices.GetRequiredService<IServiceInfoService>()
                .GetAllServiceInfoAsync();
            list = ServiceRegistryList.From(services.Select(x => x.ToApiServiceInfoVM()));
        }
        catch (DatabaseUnavailableException)
        {
            RegistryUnavailable(context);
            return;
        }

        var etag = new EntityTagHeaderValue($"\"{list.Version}\"");
        context.Response.GetTypedHeaders().ETag = etag;
        var ifNoneMatch = context.Request.GetTypedHeaders().IfNoneMatch;
        if (ifNoneMatch.Any(x => x.Equals(EntityTagHeaderValue.Any) || x.Compare(etag, false)))
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.ContentLength = list.All.Length;
        await context.Response.Body.WriteAsync(list.All, context.RequestAborted);
    }

    private static void RegistryUnavailable(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = ((int)RetryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
    }

    private async Task ChannelAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var stopping =
            CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        var connection = hub.Add(socket, RemoteIp(context.Request));
        try
        {
            var current = store.Current;
            if (current != null)
                await hub.SendAsync(connection,
                    new NodeSyncMessage { Type = NodeSyncMessage.SnapshotType, Version = current.Version },
                    stopping.Token);

            while (true)
            {
                var message = await NodeSyncChannel.ReceiveAsync(socket, stopping.Token);
                if (message == null) break;
                hub.Touch(connection);
                if (message.Type == NodeSyncMessage.ReportType)
                {
                    var refusal = hub.Report(connection, message, identity.NodeId);
                    if (refusal != null)
                    {
                        await hub.SendAsync(connection,
                            new NodeSyncMessage { Type = NodeSyncMessage.RefusedType, Error = refusal },
                            stopping.Token);
                        break;
                    }
                }
                else if (message.Type == NodeSyncMessage.ResponseType) hub.Respond(connection, message);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
        {
            // The service node went away or this node is stopping; the service node reconnects.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Node channel to {RemoteIp} failed.", connection.Info.RemoteIp);
        }
        finally
        {
            hub.Remove(connection);
            await NodeSyncChannel.CloseQuietlyAsync(socket);
        }
    }

    private static string RemoteIp(HttpRequest request)
    {
        var forwarded = request.Headers["X-Forwarded-For"].ToString();
        if (!string.IsNullOrEmpty(forwarded)) return forwarded.Split(',')[0].Trim();
        return request.HttpContext.Connection.RemoteIpAddress?.ToString();
    }

    private static byte[] Hash(string token)
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }

    private sealed record SerializedSnapshot(string Version, byte[] Bytes);
}

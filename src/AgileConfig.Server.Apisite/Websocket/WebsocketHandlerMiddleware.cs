using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Apisite.Websocket.MessageHandlers;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.Websocket;

public class WebsocketHandlerMiddleware
{
    private const string ClientApiV2Protocol = "agileconfig.v2";
    private readonly ILogger _logger;
    private readonly RequestDelegate _next;
    private readonly IWebsocketCollection _websocketCollection;

    public WebsocketHandlerMiddleware(
        RequestDelegate next,
        IWebsocketCollection websocketCollection,
        ILoggerFactory loggerFactory
    )
    {
        _next = next;
        _logger = loggerFactory.CreateLogger<WebsocketHandlerMiddleware>();
        _websocketCollection = websocketCollection;
    }

    public async Task Invoke(
        HttpContext context,
        IAppBasicAuthService appBasicAuth,
        INodeSnapshotStore snapshotStore)
    {
        if (context.Request.Path == "/ws")
        {
            if (context.WebSockets.IsWebSocketRequest)
            {
                if (!await appBasicAuth.ValidAsync(context.Request))
                {
                    context.Response.StatusCode = 401;
                    await context.Response.WriteAsync("basic auth failed .");
                    return;
                }

                var appId = context.Request.Headers["appid"];
                if (string.IsNullOrEmpty(appId))
                {
                    var appIdSecret = appBasicAuth.GetAppIdSecret(context.Request);
                    appId = appIdSecret.Item1;
                }

                appId = HttpUtility.UrlDecode(appId);

                var env = context.Request.Headers["env"];
                if (!string.IsNullOrEmpty(env))
                {
                    env = HttpUtility.UrlDecode(env);
                }
                else
                {
                    env = "DEV";
                    _logger.LogInformation("Websocket client request No ENV property , set default DEV ");
                }

                context.Request.Query.TryGetValue("client_name", out var name);
                if (!string.IsNullOrEmpty(name)) name = HttpUtility.UrlDecode(name);

                context.Request.Query.TryGetValue("client_tag", out var tag);
                if (!string.IsNullOrEmpty(tag)) tag = HttpUtility.UrlDecode(tag);

                var protocol = context.WebSockets.WebSocketRequestedProtocols.Contains(ClientApiV2Protocol, StringComparer.Ordinal)
                    ? ClientApiV2Protocol : null;
                var webSocket = await context.WebSockets.AcceptWebSocketAsync(protocol);

                var clientIp = GetRemoteIp(context.Request);
                var client = new WebsocketClient
                {
                    Client = webSocket,
                    Id = Guid.NewGuid().ToString(),
                    AppId = appId,
                    LastHeartbeatTime = DateTime.Now,
                    Name = name,
                    Tag = tag,
                    Ip = clientIp.ToString(),
                    Env = env
                };
                _websocketCollection.AddClient(client);
                _logger.LogInformation("Websocket client {0} Added ", client.Id);

                try
                {
                    // The registry is only registered on the management node; service nodes get null here and
                    // forward heartbeats with the registry forwarder instead.
                    await Handle(context, client, snapshotStore,
                        context.RequestServices.GetService<IRegisterCenterService>(),
                        context.RequestServices.GetService<IServiceInfoService>(),
                        context.RequestServices.GetService<RegistryForwarder>());
                }
                catch (WebSocketException)
                {
                    _logger.LogInformation("client {0} closed the websocket connection directly .", client.Id);
                    await _websocketCollection.RemoveClient(client, WebSocketCloseStatus.Empty, null);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Handle websocket client {0} err .", client.Id);
                    await _websocketCollection.RemoveClient(client, WebSocketCloseStatus.Empty, null);
                }
            }
            else
            {
                context.Response.StatusCode = 400;
            }
        }
        else
        {
            await _next(context);
        }
    }

    public IPAddress GetRemoteIp(HttpRequest httpRequest)
    {
        IPAddress ip;
        var headers = httpRequest.Headers.ToList();
        if (headers.Exists(kvp => kvp.Key == "X-Forwarded-For"))
        {
            // when running behind a load balancer you can expect this header
            var header = headers.First(kvp => kvp.Key == "X-Forwarded-For").Value.ToString();
            IPAddress.TryParse(header, out ip);
        }
        else
        {
            // this will always have a value (running locally in development won't have the header)
            ip = httpRequest.HttpContext.Connection.RemoteIpAddress;
        }

        return ip;
    }

    /// <summary>
    ///     Handle messages from clients.
    ///     If the payload is "ping", it is the legacy client heartbeat message.
    ///     Messages starting with "c:" come from configuration center clients.
    ///     Messages starting with "s:" come from service center clients.
    /// </summary>
    /// <param name="context">HTTP context associated with the websocket connection.</param>
    /// <param name="socketClient">Active websocket client wrapper.</param>
    /// <param name="snapshotStore">Snapshot used to answer configuration messages without the database.</param>
    /// <param name="registerCenterService">Registration center service used to process registry updates.</param>
    /// <param name="serviceInfoService">Service information service used for service center messages.</param>
    /// <param name="registryForwarder">Forwards registry heartbeats on a service node; null on the management node.</param>
    private async Task Handle(
        HttpContext context,
        WebsocketClient socketClient,
        INodeSnapshotStore snapshotStore,
        IRegisterCenterService registerCenterService,
        IServiceInfoService serviceInfoService,
        RegistryForwarder registryForwarder)
    {
        var messageHandlers =
            new WebsocketMessageHandlers(snapshotStore, registerCenterService, serviceInfoService, registryForwarder);
        var buffer = new byte[1024 * 2];
        var registryFailureLogged = false;
        WebSocketReceiveResult result;
        do
        {
            result = await socketClient.Client.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
            if (result.CloseStatus.HasValue) break;
            socketClient.LastHeartbeatTime = DateTime.Now;
            var message = await ReadWebsocketMessage(result, buffer);

            foreach (var messageHandlersMessageHandler in messageHandlers.MessageHandlers)
                if (messageHandlersMessageHandler.Hit(context.Request))
                    try
                    {
                        await messageHandlersMessageHandler.Handle(message, context.Request, socketClient);
                    }
                    catch (Exception exception) when (message.StartsWith("s:", StringComparison.Ordinal) &&
                                                      exception is not WebSocketException)
                    {
                        // Service registry messages need the database. Their failure must not close the
                        // connection, because the same connection delivers configuration updates.
                        if (!registryFailureLogged)
                            _logger.LogWarning(exception,
                                "Service registry message from client {ClientId} could not be handled.",
                                socketClient.Id);
                        registryFailureLogged = true;
                    }
        } while (!result.CloseStatus.HasValue);

        _logger.LogInformation(
            $"Websocket close , closeStatus:{result.CloseStatus} closeDesc:{result.CloseStatusDescription}");
        await _websocketCollection.RemoveClient(socketClient, result.CloseStatus, result.CloseStatusDescription);
    }

    private async Task<string> ReadWebsocketMessage(WebSocketReceiveResult result, ArraySegment<byte> buffer)
    {
        using (var ms = new MemoryStream())
        {
            ms.Write(buffer.Array, buffer.Offset, result.Count);
            if (result.MessageType == WebSocketMessageType.Text)
            {
                ms.Seek(0, SeekOrigin.Begin);
                using var reader = new StreamReader(ms, Encoding.UTF8);
                return await reader.ReadToEndAsync();
            }

            return "";
        }
    }
}
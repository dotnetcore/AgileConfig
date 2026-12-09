using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;

namespace AgileConfig.Server.Apisite.Websocket.MessageHandlers;

/// <summary>
///     Message handler.
/// </summary>
internal class MessageHandler : IMessageHandler
{
    private readonly IRegisterCenterService _registerCenterService;
    private readonly RegistryForwarder _registryForwarder;
    private readonly IServiceInfoService _serviceInfoService;
    private readonly INodeSnapshotStore _snapshotStore;

    public MessageHandler(
        INodeSnapshotStore snapshotStore,
        IRegisterCenterService registerCenterService,
        IServiceInfoService serviceInfoService,
        RegistryForwarder registryForwarder = null)
    {
        _snapshotStore = snapshotStore;
        _registerCenterService = registerCenterService;
        _serviceInfoService = serviceInfoService;
        _registryForwarder = registryForwarder;
    }

    private int ClientVersion { get; set; }

    public bool Hit(HttpRequest request)
    {
        var ver = request.Headers["client-v"];
        if (string.IsNullOrEmpty(ver)) return false;

        if (int.TryParse(ver.ToString().Replace(".", ""), out var verInt))
        {
            ClientVersion = verInt;

            return verInt >= 160;
        }

        return false;
    }

    public async Task Handle(string message, HttpRequest request, WebsocketClient client)
    {
        message ??= "";

        // "ping" is old version
        if (message is "ping" or "c:ping")
        {
            // Reply with the MD5 of the local data for legacy heartbeat messages.
            var appId = request.Headers["appid"];
            appId = HttpUtility.UrlDecode(appId);
            var env = request.Headers["env"].ToString();

            // Versions 1.7.6 and earlier compare the MD5; later versions compare the publish timeline id.
            var data = WebsocketMessageHandlers.ConfigVersion(_snapshotStore, appId, env, ClientVersion <= 176);

            await SendMessage(client.Client, JsonConvert.SerializeObject(new WebsocketAction
            {
                Action = ActionConst.Ping,
                Module = ActionModule.ConfigCenter,
                Data = data
            }));
        }
        else if (message.StartsWith("s:", StringComparison.Ordinal) && _registerCenterService == null)
        {
            // A service node has no registry: heartbeats are forwarded to the management node. Other registry
            // messages are answered explicitly, and the configuration connection stays open.
            if (_registryForwarder != null && message.StartsWith("s:ping:", StringComparison.Ordinal))
            {
                var heartbeat = await _registryForwarder.HeartbeatAsync(message[7..], CancellationToken.None);
                if (heartbeat.Status == RegistryHeartbeatStatus.Received)
                    await SendMessage(client.Client, JsonConvert.SerializeObject(new WebsocketAction
                    {
                        Action = ActionConst.Ping,
                        Module = ActionModule.RegisterCenter,
                        Data = heartbeat.ServicesVersion
                    }));
                // Like the management node, no answer for an instance the registry does not know.
                else if (heartbeat.Status == RegistryHeartbeatStatus.Failed)
                    await SendMessage(client.Client, JsonConvert.SerializeObject(new WebsocketAction
                    {
                        Action = ServiceNodeRegistryMiddleware.ErrorAction,
                        Module = ActionModule.RegisterCenter,
                        Data = RegistryForwarder.UpstreamUnavailableMessage
                    }));
            }
            else
            {
                await SendMessage(client.Client, JsonConvert.SerializeObject(new WebsocketAction
                {
                    Action = ServiceNodeRegistryMiddleware.ErrorAction,
                    Module = ActionModule.RegisterCenter,
                    Data = ServiceNodeRegistryMiddleware.UnavailableMessage
                }));
            }
        }
        else if (message.StartsWith("s:ping:"))
        {
            // Update the heartbeat timestamp for register-center clients.
            var id = message.Substring(7, message.Length - 7);
            var heartBeatResult = await _registerCenterService.ReceiveHeartbeatAsync(id);
            if (heartBeatResult)
            {
                var version = await _serviceInfoService.ServicesMD5Cache();
                await SendMessage(client.Client, JsonConvert.SerializeObject(new WebsocketAction
                {
                    Action = ActionConst.Ping,
                    Module = ActionModule.RegisterCenter,
                    Data = version
                }));
            }
        }
        else if (message == "loaded")
        {
            // The client reports that configuration data was loaded successfully.
            client.LastRefreshTime = DateTime.Now;
        }
        else
        {
            // Reply with 0 when the message cannot be handled.
            await SendMessage(client.Client, "0");
        }
    }

    private async Task SendMessage(WebSocket webSocket, string message)
    {
        var data = Encoding.UTF8.GetBytes(message);
        await webSocket.SendAsync(new ArraySegment<byte>(data, 0, data.Length), WebSocketMessageType.Text, true,
            CancellationToken.None);
    }
}
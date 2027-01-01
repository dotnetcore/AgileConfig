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
        else if (message.StartsWith("s:ping:", StringComparison.Ordinal))
        {
            // Update the heartbeat timestamp for register-center clients. As in 1.13.4, no answer when the
            // heartbeat is not recorded.
            var (received, servicesVersion) =
                await ReceiveHeartbeatAsync(message[7..], request.Headers.Authorization.ToString());
            if (received)
                await SendMessage(client.Client, JsonConvert.SerializeObject(new WebsocketAction
                {
                    Action = ActionConst.Ping,
                    Module = ActionModule.RegisterCenter,
                    Data = servicesVersion
                }));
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

    /// <summary>
    ///     Records the heartbeat in the registry, or on a service node, which has no registry, in the registry of the
    ///     management node. While the management node cannot be reached the heartbeat is not recorded and the
    ///     configuration connection stays open.
    /// </summary>
    private async Task<(bool Received, string ServicesVersion)> ReceiveHeartbeatAsync(string id, string authorization)
    {
        if (_registerCenterService == null)
        {
            var heartbeat = await _registryForwarder.HeartbeatAsync(id, authorization, CancellationToken.None);
            return (heartbeat.Status == RegistryHeartbeatStatus.Received, heartbeat.ServicesVersion);
        }

        if (!await _registerCenterService.ReceiveHeartbeatAsync(id)) return (false, null);
        return (true, await _serviceInfoService.ServicesMD5Cache());
    }

    private async Task SendMessage(WebSocket webSocket, string message)
    {
        var data = Encoding.UTF8.GetBytes(message);
        await webSocket.SendAsync(new ArraySegment<byte>(data, 0, data.Length), WebSocketMessageType.Text, true,
            CancellationToken.None);
    }
}
using System;
using System.Collections.Generic;
using Agile.Config.Protocol;

namespace AgileConfig.Server.IService;

public class ClientInfo
{
    public string Id { get; set; }

    public string AppId { get; set; }

    /// <summary>
    ///     Id of the node the client is connected to.
    /// </summary>
    public string Address { get; set; }

    public string Tag { get; set; }

    public string Name { get; set; }

    public string Ip { get; set; }

    public string Env { get; set; }

    public DateTime LastHeartbeatTime { get; set; }

    public DateTime? LastRefreshTime { get; set; }
}

public class ClientInfos
{
    public int ClientCount { get; set; }

    public List<ClientInfo> Infos { get; set; }
}

/// <summary>
///     Sends an action to all configuration clients: those of the management node and, through the node channel,
///     those of the connected service nodes.
/// </summary>
public interface IClientBroadcaster
{
    void SendActionToAll(WebsocketAction action);
}

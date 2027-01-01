using System;

namespace AgileConfig.Server.Apisite.Controllers.api.Models;

public class ApiNodeVM
{
    /// <summary>
    ///     Node id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    ///     <c>management</c> or <c>service</c>.
    /// </summary>
    public string Role { get; set; }

    /// <summary>
    ///     Address a service node connected from; null for the management node.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    ///     Configuration snapshot version the node serves.
    /// </summary>
    public string SnapshotVersion { get; set; }

    /// <summary>
    ///     Number of configuration clients connected to the node.
    /// </summary>
    public int ClientCount { get; set; }

    public DateTimeOffset? ConnectedAt { get; set; }

    /// <summary>
    ///     Last message received from a service node over the node channel.
    /// </summary>
    public DateTimeOffset? LastHeartbeatAt { get; set; }

    /// <summary>
    ///     Last report of a service node's snapshot version and client count.
    /// </summary>
    public DateTimeOffset? LastReportAt { get; set; }

    public bool Online { get; set; }
}
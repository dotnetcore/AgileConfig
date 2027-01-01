using System;

namespace AgileConfig.Server.Apisite.Controllers.api.v2.Models;

public sealed class NodeResource
{
    public string Id { get; init; }

    /// <summary><c>management</c> or <c>service</c>.</summary>
    public string Role { get; init; }

    /// <summary>Address a service node connected from; null for the management node.</summary>
    public string Address { get; init; }

    public string SnapshotVersion { get; init; }
    public int ClientCount { get; init; }
    public DateTimeOffset? ConnectedAt { get; init; }
    public DateTimeOffset? LastHeartbeatAt { get; init; }
    public DateTimeOffset? LastReportAt { get; init; }
    public bool Online { get; init; }
}
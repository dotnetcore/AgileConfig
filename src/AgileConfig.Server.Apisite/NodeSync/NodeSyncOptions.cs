using System;
using Microsoft.Extensions.Configuration;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Node role and sync settings. A node with <c>node:upstream</c> is a service node that syncs its snapshot from
///     that management node; without it the node is the management node.
/// </summary>
public sealed class NodeSyncOptions
{
    public const string TokenHeader = "X-AgileConfig-Node-Token";
    public const string SnapshotPath = "/nodesync/snapshot";
    public const string ChannelPath = "/nodesync/ws";

    private NodeSyncOptions()
    {
    }

    /// <summary>Base address of the management node; null on the management node.</summary>
    public Uri Upstream { get; private init; }

    /// <summary>Node token; null when not configured.</summary>
    public string Token { get; private init; }

    public TimeSpan SyncInterval { get; private init; }

    /// <summary>How long a service node may serve a snapshot it could not confirm; zero means no limit.</summary>
    public TimeSpan MaxStale { get; private init; }

    public bool IsServiceNode => Upstream != null;

    public Uri SnapshotUri => new(Upstream, SnapshotPath.TrimStart('/'));

    public Uri ChannelUri
    {
        get
        {
            var builder = new UriBuilder(new Uri(Upstream, ChannelPath.TrimStart('/')))
            {
                Scheme = Upstream.Scheme == Uri.UriSchemeHttps ? "wss" : "ws"
            };
            return builder.Uri;
        }
    }

    public static bool IsServiceNodeConfiguration(IConfiguration configuration)
    {
        return !string.IsNullOrWhiteSpace(configuration["node:upstream"]);
    }

    public static NodeSyncOptions From(IConfiguration configuration)
    {
        var interval = configuration.GetValue("node:syncIntervalSeconds", 30);
        if (interval <= 0) throw new ArgumentException("node:syncIntervalSeconds must be greater than 0.");

        var maxStale = configuration.GetValue("node:snapshotMaxStaleSeconds", 0);
        if (maxStale < 0) throw new ArgumentException("node:snapshotMaxStaleSeconds must not be negative.");

        var token = configuration["node:token"];
        if (string.IsNullOrWhiteSpace(token)) token = null;

        Uri upstream = null;
        var upstreamValue = configuration["node:upstream"];
        if (!string.IsNullOrWhiteSpace(upstreamValue))
        {
            if (!Uri.TryCreate(upstreamValue.Trim(), UriKind.Absolute, out upstream) ||
                (upstream.Scheme != Uri.UriSchemeHttp && upstream.Scheme != Uri.UriSchemeHttps))
                throw new ArgumentException(
                    "node:upstream must be the absolute http or https address of the management node.");
            if (token == null)
                throw new ArgumentException("node:token is required on a service node (node:upstream is set).");

            // Keep a path base of the management node: relative sync paths are resolved under it.
            if (!upstream.AbsolutePath.EndsWith('/'))
                upstream = new UriBuilder(upstream) { Path = upstream.AbsolutePath + "/" }.Uri;
        }

        return new NodeSyncOptions
        {
            Upstream = upstream,
            Token = token,
            SyncInterval = TimeSpan.FromSeconds(interval),
            MaxStale = TimeSpan.FromSeconds(maxStale)
        };
    }
}

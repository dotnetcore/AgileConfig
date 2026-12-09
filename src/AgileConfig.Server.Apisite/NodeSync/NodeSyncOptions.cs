using System;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Node role and sync settings. A node with <c>node:upstream</c> is a service node that syncs its snapshot from
///     that management node; without it the node is the management node.
/// </summary>
public sealed partial class NodeSyncOptions
{
    public const string TokenHeader = "X-AgileConfig-Node-Token";
    public const string SnapshotPath = "/nodesync/snapshot";
    public const string ChannelPath = "/nodesync/ws";
    public const int MaxNodeIdLength = 253;

    /// <summary>How often a service node reports on the node channel, whatever its sync interval.</summary>
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);

    private NodeSyncOptions()
    {
    }

    /// <summary>Configured <c>node:id</c>; null when the id is generated and kept in the snapshot directory.</summary>
    public string NodeId { get; private init; }

    /// <summary>Base address of the management node; null on the management node.</summary>
    public Uri Upstream { get; private init; }

    /// <summary>Node token; null when not configured.</summary>
    public string Token { get; private init; }

    public TimeSpan SyncInterval { get; private init; }

    /// <summary>How long a service node may serve a snapshot it could not confirm; zero means no limit.</summary>
    public TimeSpan MaxStale { get; private init; }

    /// <summary>
    ///     Whether a service node forwards service registry requests of its clients to the management node
    ///     (<c>node:registryForward</c>, default true). When false they are answered with 501.
    /// </summary>
    public bool RegistryForward { get; private init; }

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

    /// <summary>
    ///     A node id is 1 to <see cref="MaxNodeIdLength" /> ASCII letters, digits, '.', '-' or '_', starting and
    ///     ending with a letter or digit, so host names and Kubernetes pod names can be used as they are.
    /// </summary>
    public static bool IsValidNodeId(string value)
    {
        return value is { Length: > 0 and <= MaxNodeIdLength } && NodeIdPattern().IsMatch(value);
    }

    [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9._-]*[A-Za-z0-9])?$", RegexOptions.CultureInvariant)]
    private static partial Regex NodeIdPattern();

    public static NodeSyncOptions From(IConfiguration configuration)
    {
        var interval = configuration.GetValue("node:syncIntervalSeconds", 30);
        if (interval <= 0) throw new ArgumentException("node:syncIntervalSeconds must be greater than 0.");

        var maxStale = configuration.GetValue("node:snapshotMaxStaleSeconds", 0);
        if (maxStale < 0) throw new ArgumentException("node:snapshotMaxStaleSeconds must not be negative.");

        var nodeId = configuration["node:id"]?.Trim();
        if (string.IsNullOrEmpty(nodeId)) nodeId = null;
        else if (!IsValidNodeId(nodeId))
            throw new ArgumentException(
                $"node:id '{nodeId}' is not valid: use 1 to {MaxNodeIdLength} ASCII letters, digits, '.', '-' or '_', starting and ending with a letter or digit, or leave it empty to generate one.");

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
            NodeId = nodeId,
            Upstream = upstream,
            Token = token,
            SyncInterval = TimeSpan.FromSeconds(interval),
            MaxStale = TimeSpan.FromSeconds(maxStale),
            RegistryForward = configuration.GetValue("node:registryForward", true)
        };
    }
}

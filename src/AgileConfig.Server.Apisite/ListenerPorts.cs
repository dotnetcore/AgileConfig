using System;
using System.Globalization;
using System.Linq;
using AgileConfig.Server.Apisite.NodeSync;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;

namespace AgileConfig.Server.Apisite;

/// <summary>Optional HTTP listeners. Without explicit ports the existing hosting configuration is unchanged.</summary>
public sealed class ListenerPorts
{
    public bool Enabled { get; private init; }
    public bool IsServiceNode { get; private init; }
    public int AdminPort { get; private init; }
    public int ClientPort { get; private init; }

    public bool ServesAdmin(int localPort) => !IsServiceNode && (!Enabled || localPort == AdminPort);
    public bool ServesClients(int localPort) => !Enabled || localPort == ClientPort;

    public static ListenerPorts From(IConfiguration configuration)
    {
        var admin = ReadPort(configuration, "admin_port");
        var client = ReadPort(configuration, "client_port");
        var enabled = admin.HasValue || client.HasValue;
        if (enabled && (configuration.GetSection("Kestrel:Endpoints").GetChildren().Any() ||
                        configuration.GetValue<bool>(WebHostDefaults.PreferHostingUrlsKey)))
            throw new ArgumentException(
                "admin_port/client_port cannot be combined with Kestrel:Endpoints or preferHostingUrls=true. " +
                "Use the port settings alone, or leave both empty to use the existing hosting configuration.");

        return new ListenerPorts
        {
            Enabled = enabled,
            IsServiceNode = NodeSyncOptions.IsServiceNodeConfiguration(configuration),
            AdminPort = admin ?? 5000,
            ClientPort = client ?? 5000
        };
    }

    public static void ConfigureKestrel(WebHostBuilderContext context, KestrelServerOptions options)
    {
        var ports = From(context.Configuration);
        if (!ports.Enabled) return;

        // Explicit listeners override urls. A service node never opens an admin-only listener.
        options.ListenAnyIP(ports.ClientPort);
        if (!ports.IsServiceNode && ports.AdminPort != ports.ClientPort)
            options.ListenAnyIP(ports.AdminPort);
    }

    private static int? ReadPort(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
            port is < 1 or > 65535)
            throw new ArgumentException($"{key} must be an integer from 1 to 65535, or empty.");
        return port;
    }
}

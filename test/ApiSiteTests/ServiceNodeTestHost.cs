using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ApiSiteTests;

/// <summary>
///     A service node: <c>node:upstream</c> and <c>node:token</c> are set and there is no database. It syncs from an
///     in-memory management node through <see cref="TestNodeSyncTransport" />.
/// </summary>
internal sealed class ServiceNodeTestHost : IDisposable
{
    private readonly TestServer _server;
    private readonly IWebHost _host;

    public ServiceNodeTestHost(TestNodeSyncTransport transport, string token, string snapshotDirectory,
        Action<Dictionary<string, string>> configureSettings = null,
        Action<IServiceCollection> configureServices = null, bool useKestrel = false)
    {
        var contentRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "AgileConfig.Server.Apisite"));
        var settings = new Dictionary<string, string>
        {
            ["node:upstream"] = "http://localhost/",
            ["node:token"] = token,
            // Only to keep test runs apart; the default is data/snapshot under the content root.
            ["node:snapshotDir"] = snapshotDirectory
        };
        configureSettings?.Invoke(settings);

        var builder = new WebHostBuilder()
            .UseEnvironment("Development")
            .UseContentRoot(contentRoot)
            .UseConfiguration(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .ConfigureLogging(logging => logging.ClearProviders())
            .UseStartup<Startup>()
            .ConfigureTestServices(services =>
            {
                if (transport != null) services.AddSingleton<INodeSyncTransport>(transport);
                configureServices?.Invoke(services);
            });
        if (useKestrel)
        {
            _host = builder.UseKestrel(ListenerPorts.ConfigureKestrel).Build();
            _host.Start();
            Client = new HttpClient
            {
                BaseAddress = new Uri(_host.ServerFeatures.Get<IServerAddressesFeature>().Addresses.Single()
                    .Replace("[::]", "127.0.0.1"))
            };
        }
        else
        {
            _server = new TestServer(builder);
            Client = _server.CreateClient();
        }
    }

    public HttpClient Client { get; }
    public TestServer Server => _server;
    public IServiceProvider Services => _server?.Services ?? _host.Services;
    public string[] Addresses => _host.ServerFeatures.Get<IServerAddressesFeature>().Addresses.ToArray();
    public string NodeId => Services.GetRequiredService<NodeSyncClient>().NodeId;
    public NodeSnapshot Snapshot => Services.GetRequiredService<INodeSnapshotStore>().Current;

    public void Dispose()
    {
        Client.Dispose();
        _server?.Dispose();
        _host?.Dispose();
    }
}

/// <summary>
///     Connects a service node to a management node's <see cref="TestServer" /> and can take that connection away.
/// </summary>
internal sealed class TestNodeSyncTransport : INodeSyncTransport
{
    private readonly HttpClient _client;
    private readonly ConcurrentQueue<WebSocket> _sockets = new();
    private readonly TestServer _upstream;
    private volatile bool _channelDisabled;
    private int _lastStatusCode;
    private volatile bool _offline;

    /// <param name="upstream">The management node; null for a management node that cannot be reached.</param>
    public TestNodeSyncTransport(TestServer upstream)
    {
        _upstream = upstream;
        _client = upstream?.CreateClient();
        _offline = upstream == null;
    }

    /// <summary>Requests to the management node fail as if the network were down.</summary>
    public bool Offline
    {
        get => _offline;
        set => _offline = value;
    }

    /// <summary>The node channel cannot be opened, so change notifications are lost.</summary>
    public bool ChannelDisabled
    {
        get => _channelDisabled;
        set => _channelDisabled = value;
    }

    /// <summary>Status of the last response of the management node.</summary>
    public HttpStatusCode? LastStatusCode
    {
        get
        {
            var code = Volatile.Read(ref _lastStatusCode);
            return code > 0 ? (HttpStatusCode)code : null;
        }
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (_offline) throw new HttpRequestException("The management node cannot be reached.");
        var response = await _client.SendAsync(request, cancellationToken);
        Volatile.Write(ref _lastStatusCode, (int)response.StatusCode);
        return response;
    }

    public async Task<WebSocket> ConnectAsync(Uri uri, string token, CancellationToken cancellationToken)
    {
        if (_offline || _channelDisabled) throw new WebSocketException("The node channel cannot be opened.");

        var client = _upstream.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            request.Headers[NodeSyncOptions.TokenHeader] = token;
            request.Headers["X-Forwarded-For"] = "127.0.0.2";
        };
        var socket = await client.ConnectAsync(uri, cancellationToken);
        _sockets.Enqueue(socket);
        return socket;
    }

    /// <summary>
    ///     Loses the network to the management node: requests fail and open node channels break.
    /// </summary>
    public void GoOffline()
    {
        _offline = true;
        while (_sockets.TryDequeue(out var socket)) socket.Abort();
    }
}

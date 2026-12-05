using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace ApiSiteTests;

/// <summary>
///     A management node and a service node in one process: the service node has no database and serves
///     configuration clients from the snapshot it syncs from the management node.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ServiceNodeIntegrationTests
{
    private const string Token = "service-node-token";
    private const string AppId = "service-node-app";
    private const string Secret = "service-node-secret";
    private const string V1Path = "/api/config/app/" + AppId + "?env=DEV";
    private const string V2Path = "/api/v2/applications/" + AppId + "/environments/DEV/published-configurations";

    private string[] _originalEnvironments;
    private string _snapshotDirectory;

    [TestInitialize]
    public void Initialize()
    {
        _originalEnvironments = ISettingService.EnvironmentList;
        _snapshotDirectory = Path.Combine(Path.GetTempPath(), "AgileConfig.ServiceNodeTests",
            Guid.NewGuid().ToString("N"));
    }

    [TestCleanup]
    public void Cleanup()
    {
        ISettingService.EnvironmentList = _originalEnvironments;
        try
        {
            if (Directory.Exists(_snapshotDirectory)) Directory.Delete(_snapshotDirectory, true);
        }
        catch
        {
        }
    }

    [TestMethod]
    public async Task ServiceNode_StartsWithOnlyUpstreamAndToken_AndFollowsReleases()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        var firstRelease = await PublishAsync(management, "value-1");

        using var node = new ServiceNodeTestHost(new TestNodeSyncTransport(management.Server), Token,
            _snapshotDirectory);
        await WaitUntilReadyAsync(node);
        Assert.AreEqual(ManagementSnapshot(management).Version, node.Snapshot.Version);
        await AssertStatusAsync(node, true);
        await WaitUntilAsync(() => node.Services.GetRequiredService<NodeSnapshotSyncState>().LastSucceeded == true,
            "the sync was recorded");
        await AssertClientsAreServedAsync(node.Client, "value-1", firstRelease);
        using var wrongSecret = await GetAsync(node.Client, V1Path, "wrong");
        Assert.AreEqual(HttpStatusCode.Forbidden, wrongSecret.StatusCode);

        // The management node knows which service node is connected and which snapshot it serves.
        var hub = management.Services.GetRequiredService<NodeSyncHub>();
        await WaitUntilAsync(() => hub.Nodes.Any(x => x.NodeId == node.NodeId &&
                                                      x.SnapshotVersion == node.Snapshot.Version),
            "the service node reported its snapshot");
        Assert.AreEqual("127.0.0.2", hub.Nodes.Single().RemoteIp);

        using var socket = await ConnectAsync(node.Server);
        Assert.AreEqual(firstRelease, (await PingAsync(socket)).Data);

        // The periodic check runs every 30 seconds by default; the release arrives through the node channel.
        var secondRelease = await PublishAsync(management, "value-2");
        var reload = await ReceiveAsync(socket);
        Assert.AreEqual(ActionConst.Reload, reload.Action);
        Assert.AreEqual(ActionModule.ConfigCenter, reload.Module);
        await AssertClientsAreServedAsync(node.Client, "value-2", secondRelease);
        Assert.AreEqual(secondRelease, (await PingAsync(socket)).Data);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    [TestMethod]
    public async Task ServiceNode_RecoversALostNotification_WithItsPeriodicCheck()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        await PublishAsync(management, "value-1");
        var transport = new TestNodeSyncTransport(management.Server) { ChannelDisabled = true };

        using var node = new ServiceNodeTestHost(transport, Token, _snapshotDirectory,
            x => x["node:syncIntervalSeconds"] = "1");
        await WaitUntilReadyAsync(node);
        using var socket = await ConnectAsync(node.Server);
        await PingAsync(socket);

        var secondRelease = await PublishAsync(management, "value-2");
        Assert.AreEqual(ActionConst.Reload, (await ReceiveAsync(socket)).Action);
        await AssertClientsAreServedAsync(node.Client, "value-2", secondRelease);
        Assert.IsEmpty(management.Services.GetRequiredService<NodeSyncHub>().Nodes);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    [TestMethod]
    public async Task ServiceNode_KeepsServing_WhileTheManagementNodeIsDown_AndAfterARestart()
    {
        var management = StartManagementNode();
        string release;
        string nodeId;
        string legacyMd5;
        try
        {
            await AddAppAsync(management);
            release = await PublishAsync(management, "value-1");
            legacyMd5 = ManagementSnapshot(management).GetEntry(AppId, "DEV").LegacyMd5;

            var transport = new TestNodeSyncTransport(management.Server);
            using var node = new ServiceNodeTestHost(transport, Token, _snapshotDirectory,
                x => x["node:syncIntervalSeconds"] = "1");
            await WaitUntilReadyAsync(node);
            nodeId = node.NodeId;

            transport.GoOffline();
            management.Dispose();
            management = null;
            // Several periodic checks fail meanwhile.
            await Task.Delay(TimeSpan.FromSeconds(2));
            await WaitUntilAsync(
                () => node.Services.GetRequiredService<NodeSnapshotSyncState>().LastSucceeded == false,
                "the failed syncs were recorded");

            using var ready = await node.Client.GetAsync("/health/ready");
            Assert.AreEqual(HttpStatusCode.OK, ready.StatusCode);
            await AssertClientsAreServedAsync(node.Client, "value-1", release);
        }
        finally
        {
            management?.Dispose();
        }

        // A restart with the same directory serves the saved snapshot without the management node.
        using var restarted = new ServiceNodeTestHost(new TestNodeSyncTransport(null), Token, _snapshotDirectory);
        using (var ready = await restarted.Client.GetAsync("/health/ready"))
        {
            Assert.AreEqual(HttpStatusCode.OK, ready.StatusCode);
        }

        Assert.AreEqual(nodeId, restarted.NodeId);
        await AssertClientsAreServedAsync(restarted.Client, "value-1", release);
        using var socket = await ConnectAsync(restarted.Server);
        Assert.AreEqual(release, (await PingAsync(socket)).Data);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);

        // Clients 1.7.6 and earlier compare the MD5 of the configuration.
        using var legacy = await ConnectAsync(restarted.Server, "1.7.6");
        Assert.AreEqual(legacyMd5, (await PingAsync(legacy)).Data);
        await legacy.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        using var oldest = await ConnectAsync(restarted.Server, null);
        await SendAsync(oldest, "ping");
        Assert.AreEqual($"V:{legacyMd5}", await ReceiveTextAsync(oldest));
        await oldest.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    [TestMethod]
    public async Task ServiceNode_StopsServingAStaleSnapshot_AndCatchesUpWhenTheManagementNodeIsBack()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        await PublishAsync(management, "value-1");
        var transport = new TestNodeSyncTransport(management.Server);

        using var node = new ServiceNodeTestHost(transport, Token, _snapshotDirectory, x =>
        {
            x["node:syncIntervalSeconds"] = "1";
            x["node:snapshotMaxStaleSeconds"] = "3";
        });
        await WaitUntilReadyAsync(node);

        transport.GoOffline();
        var secondRelease = await PublishAsync(management, "value-2");
        await WaitUntilAsync(async () =>
        {
            using var ready = await node.Client.GetAsync("/health/ready");
            return ready.StatusCode == HttpStatusCode.ServiceUnavailable;
        }, "the snapshot became stale");
        using (var stale = await GetAsync(node.Client, V1Path))
        {
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, stale.StatusCode);
            Assert.IsTrue(stale.Headers.Contains("Retry-After"));
        }

        using (var v2 = await GetAsync(node.Client, V2Path))
        {
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, v2.StatusCode);
        }

        transport.Offline = false;
        await WaitUntilReadyAsync(node);
        await AssertClientsAreServedAsync(node.Client, "value-2", secondRelease);
    }

    [TestMethod]
    public async Task ServiceNode_WithAWrongToken_IsNotReady()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        await PublishAsync(management, "value-1");
        var transport = new TestNodeSyncTransport(management.Server) { ChannelDisabled = true };

        using var node = new ServiceNodeTestHost(transport, "wrong-token", _snapshotDirectory);
        await WaitUntilAsync(() => transport.LastStatusCode == HttpStatusCode.Unauthorized,
            "the management node rejected the token");

        using var ready = await node.Client.GetAsync("/health/ready");
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        await AssertStatusAsync(node, false);
        using var read = await GetAsync(node.Client, V1Path);
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, read.StatusCode);
        Assert.IsNull(node.Snapshot);
    }

    [TestMethod]
    public async Task ServiceNode_ServesOnlyConfigurationClients()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        var release = await PublishAsync(management, "value-1");
        using var node = new ServiceNodeTestHost(new TestNodeSyncTransport(management.Server), Token,
            _snapshotDirectory);
        await WaitUntilReadyAsync(node);

        var admin = V2ApiSiteTestHost.BasicAuthentication("admin", "1");
        foreach (var (method, path) in new[]
                 {
                     (HttpMethod.Get, "/"),
                     (HttpMethod.Get, "/ui"),
                     (HttpMethod.Get, "/api/app"),
                     (HttpMethod.Post, "/api/config"),
                     (HttpMethod.Get, "/api/v2/applications"),
                     (HttpMethod.Get, "/api/v2/applications/" + AppId),
                     (HttpMethod.Get, "/report/Clients"),
                     (HttpMethod.Get, NodeSyncOptions.SnapshotPath)
                 })
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = admin;
            request.Headers.Add(NodeSyncOptions.TokenHeader, Token);
            using var response = await node.Client.SendAsync(request);
            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode, $"{method} {path}");
        }

        // The service registry lives in the management node's database.
        foreach (var path in new[] { "/api/registercenter/services", "/api/v2/service-instances" })
        {
            using var response = await GetAsync(node.Client, path);
            Assert.AreEqual(HttpStatusCode.NotImplemented, response.StatusCode, path);
            Assert.AreEqual(ServiceNodeRegistryMiddleware.UnavailableMessage,
                (await V2ApiSiteTestHost.ReadJsonAsync(response)).GetProperty("message").GetString());
        }

        using var socket = await ConnectAsync(node.Server);
        await SendAsync(socket, "s:ping:some-service");
        var error = await ReceiveAsync(socket);
        Assert.AreEqual(ServiceNodeRegistryMiddleware.ErrorAction, error.Action);
        Assert.AreEqual(ActionModule.RegisterCenter, error.Module);
        Assert.AreEqual(ServiceNodeRegistryMiddleware.UnavailableMessage, error.Data);
        // The configuration connection stays open.
        Assert.AreEqual(release, (await PingAsync(socket)).Data);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    [TestMethod]
    public async Task SyncEndpoints_RequireTheNodeToken_AndAnswerWithTheCurrentSnapshot()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        await PublishAsync(management, "value-1");
        var current = ManagementSnapshot(management);

        using (var anonymous = await management.Client.GetAsync(NodeSyncOptions.SnapshotPath))
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        using (var wrong = await SnapshotAsync(management, "wrong-token"))
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        using (var response = await SnapshotAsync(management, Token))
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreEqual("application/octet-stream", response.Content.Headers.ContentType?.MediaType);
            Assert.AreEqual($"\"{current.Version}\"", response.Headers.ETag?.Tag);
            var downloaded = NodeSnapshotSerializer.Deserialize(await response.Content.ReadAsByteArrayAsync());
            Assert.AreEqual(current.Version, downloaded.Version);
            Assert.AreEqual("value-1", downloaded.GetEntry(AppId, "DEV").Configs.Single().Value);
        }

        foreach (var etag in new[] { $"\"{current.Version}\"", "*" })
        {
            using var notModified = await SnapshotAsync(management, Token, etag);
            Assert.AreEqual(HttpStatusCode.NotModified, notModified.StatusCode, etag);
        }

        using (var outdated = await SnapshotAsync(management, Token, "\"outdated\""))
        {
            Assert.AreEqual(HttpStatusCode.OK, outdated.StatusCode);
        }

        using (var channel = await SendWithTokenAsync(management, NodeSyncOptions.ChannelPath, Token))
        {
            Assert.AreEqual(HttpStatusCode.BadRequest, channel.StatusCode);
        }

        using (var unknown = await SendWithTokenAsync(management, "/nodesync/unknown", Token))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
        }
    }

    [TestMethod]
    public async Task SyncEndpoints_DoNotExist_WithoutANodeToken()
    {
        using var management = new V2ApiSiteTestHost();

        foreach (var path in new[] { NodeSyncOptions.SnapshotPath, NodeSyncOptions.ChannelPath })
        {
            using var response = await SendWithTokenAsync(management, path, Token);
            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode, path);
        }
    }

    private static V2ApiSiteTestHost StartManagementNode()
    {
        return new V2ApiSiteTestHost(configureSettings: x => x["node:token"] = Token);
    }

    private static NodeSnapshot ManagementSnapshot(V2ApiSiteTestHost management)
    {
        return management.Services.GetRequiredService<INodeSnapshotStore>().GetRequired();
    }

    private static Task<HttpResponseMessage> SnapshotAsync(V2ApiSiteTestHost management, string token,
        string etag = null)
    {
        return SendWithTokenAsync(management, NodeSyncOptions.SnapshotPath, token, etag);
    }

    private static async Task<HttpResponseMessage> SendWithTokenAsync(V2ApiSiteTestHost management, string path,
        string token, string etag = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(NodeSyncOptions.TokenHeader, token);
        if (etag != null) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
        return await management.Client.SendAsync(request);
    }

    private static async Task AssertStatusAsync(ServiceNodeTestHost node, bool snapshotReady)
    {
        using var response = await node.Client.GetAsync("/health/status");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var status = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("service", status.RootElement.GetProperty("role").GetString());
        // A service node has no database.
        Assert.AreEqual(System.Text.Json.JsonValueKind.Null, status.RootElement.GetProperty("database").ValueKind);
        Assert.AreEqual(snapshotReady, status.RootElement.GetProperty("snapshotReady").GetBoolean());
    }

    private static async Task WaitUntilReadyAsync(ServiceNodeTestHost node)
    {
        await WaitUntilAsync(async () =>
        {
            using var ready = await node.Client.GetAsync("/health/ready");
            return ready.StatusCode == HttpStatusCode.OK;
        }, "the service node is ready");
    }

    private static Task WaitUntilAsync(Func<bool> condition, string description)
    {
        return WaitUntilAsync(() => Task.FromResult(condition()), description);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string description)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out waiting until {description}.");
            await Task.Delay(100);
        }
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string secret = Secret)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = V2ApiSiteTestHost.BasicAuthentication(AppId, secret);
        return await client.SendAsync(request);
    }

    private static async Task AssertClientsAreServedAsync(HttpClient client, string value, string releaseId)
    {
        using var v1 = await GetAsync(client, V1Path);
        Assert.AreEqual(HttpStatusCode.OK, v1.StatusCode, await v1.Content.ReadAsStringAsync());
        Assert.AreEqual(releaseId, v1.Headers.GetValues("publish-time-line-id").Single());
        var v1Config = (await V2ApiSiteTestHost.ReadJsonAsync(v1)).EnumerateArray().Single();
        Assert.AreEqual("key", v1Config.GetProperty("key").GetString());
        Assert.AreEqual(value, v1Config.GetProperty("value").GetString());

        using var v2 = await GetAsync(client, V2Path);
        Assert.AreEqual(HttpStatusCode.OK, v2.StatusCode, await v2.Content.ReadAsStringAsync());
        Assert.AreEqual($"\"{releaseId}\"", v2.Headers.ETag?.Tag);
        Assert.AreEqual(value,
            (await V2ApiSiteTestHost.ReadJsonAsync(v2)).EnumerateArray().Single().GetProperty("value").GetString());
    }

    private static async Task AddAppAsync(V2ApiSiteTestHost host)
    {
        using var scope = host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppService>().AddAsync(new App
        {
            Id = AppId,
            Name = AppId,
            Secret = Secret,
            Enabled = true,
            Type = AppType.PRIVATE,
            CreateTime = DateTime.Now
        }, null);
    }

    /// <summary>
    ///     Sets the value of <c>key</c> in DEV and publishes it. Returns the id of the release.
    /// </summary>
    private static async Task<string> PublishAsync(V2ApiSiteTestHost host, string value)
    {
        using var scope = host.Services.CreateScope();
        var configs = scope.ServiceProvider.GetRequiredService<IConfigService>();
        var existing = await configs.GetByAppIdKeyEnv(AppId, "", "key", "DEV");
        if (existing == null)
        {
            await configs.AddAsync(new Config
            {
                Id = Guid.NewGuid().ToString("N"),
                AppId = AppId,
                Env = "DEV",
                Group = "",
                Key = "key",
                Value = value,
                Status = ConfigStatus.Enabled,
                EditStatus = EditStatus.Add,
                OnlineStatus = OnlineStatus.WaitPublish,
                CreateTime = DateTime.Now
            }, "DEV");
        }
        else
        {
            existing.Value = value;
            existing.EditStatus = EditStatus.Edit;
            existing.OnlineStatus = OnlineStatus.WaitPublish;
            await configs.UpdateAsync(existing, "DEV");
        }

        var (published, releaseId) = await configs.Publish(AppId, null, "test", "admin", "DEV");
        Assert.IsTrue(published);
        return releaseId;
    }

    private static async Task<WebSocket> ConnectAsync(TestServer server, string clientVersion = "1.8.0")
    {
        var client = server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            request.Headers["Authorization"] = V2ApiSiteTestHost.BasicAuthentication(AppId, Secret).ToString();
            request.Headers["appid"] = AppId;
            request.Headers["env"] = "DEV";
            if (clientVersion != null) request.Headers["client-v"] = clientVersion;
            request.Headers["X-Forwarded-For"] = "127.0.0.1";
        };
        return await client.ConnectAsync(new Uri("ws://localhost/ws"), CancellationToken.None);
    }

    private static async Task<WebsocketAction> PingAsync(WebSocket socket)
    {
        await SendAsync(socket, "c:ping");
        return await ReceiveAsync(socket);
    }

    private static Task SendAsync(WebSocket socket, string message)
    {
        return socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(message)), WebSocketMessageType.Text,
            true, CancellationToken.None);
    }

    private static async Task<WebsocketAction> ReceiveAsync(WebSocket socket)
    {
        return JsonConvert.DeserializeObject<WebsocketAction>(await ReceiveTextAsync(socket));
    }

    private static async Task<string> ReceiveTextAsync(WebSocket socket)
    {
        var buffer = new byte[4096];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
        Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
        return Encoding.UTF8.GetString(buffer, 0, result.Count);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.Controllers.api.v2.Models;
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
        await PublishAsync(management, "value-1");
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
    }

    [TestMethod]
    public async Task ServiceNode_ForwardsTheRegistryRequestsOfServiceInstances_ToTheManagementNode()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        var release = await PublishAsync(management, "value-1");
        using var node = new ServiceNodeTestHost(new TestNodeSyncTransport(management.Server), Token,
            _snapshotDirectory);
        await WaitUntilReadyAsync(node);
        var hub = management.Services.GetRequiredService<NodeSyncHub>();
        await WaitUntilAsync(() => hub.Nodes.Any(x => x.NodeId == node.NodeId), "the service node is connected");
        using var socket = await ConnectAsync(node.Server);
        Assert.AreEqual(release, (await PingAsync(socket)).Data);

        // 1.x registry API, as used by AgileConfig.Client. It authenticates like the configuration read.
        var serviceId = $"service-{Guid.NewGuid():N}";
        var registration = new
        {
            serviceId,
            serviceName = "forwarded",
            ip = "127.0.0.1",
            port = 8080,
            metaData = Array.Empty<string>(),
            checkUrl = "",
            alarmUrl = "",
            heartBeatMode = "client"
        };
        foreach (var authorization in new[] { null, AppAuthentication("wrong") })
        {
            using var rejected = await SendJsonAsync(node.Client, HttpMethod.Post, "/api/registercenter",
                registration, authorization);
            Assert.AreEqual(HttpStatusCode.Forbidden, rejected.StatusCode);
        }

        using var register = await SendJsonAsync(node.Client, HttpMethod.Post, "/api/registercenter", registration,
            AppAuthentication());
        Assert.AreEqual(HttpStatusCode.OK, register.StatusCode, await register.Content.ReadAsStringAsync());
        var uniqueId = (await V2ApiSiteTestHost.ReadJsonAsync(register)).GetProperty("uniqueId").GetString();
        Assert.IsFalse(string.IsNullOrEmpty(uniqueId));
        // The clients of the service node are told to reload their service list.
        await AssertRegistryReloadAsync(socket);

        using (var services = await GetAsync(node.Client, "/api/registercenter/services"))
        {
            Assert.AreEqual(HttpStatusCode.OK, services.StatusCode);
            Assert.IsTrue((await V2ApiSiteTestHost.ReadJsonAsync(services)).EnumerateArray()
                .Any(x => x.GetProperty("serviceId").GetString() == serviceId));
        }

        using (var online = await GetAsync(node.Client, "/api/registercenter/services/online"))
        {
            Assert.AreEqual(HttpStatusCode.OK, online.StatusCode);
        }

        // Heartbeats over the configuration connection are recorded by the management node.
        using (var anonymous = await SendJsonAsync(management.Client, HttpMethod.Post,
                   "/api/registercenter/heartbeat", new { uniqueId }))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, anonymous.StatusCode);
        }

        using var direct = await SendJsonAsync(management.Client, HttpMethod.Post, "/api/registercenter/heartbeat",
            new { uniqueId }, AppAuthentication());
        var servicesVersion = (await V2ApiSiteTestHost.ReadJsonAsync(direct)).GetProperty("data").GetString();
        Assert.IsFalse(string.IsNullOrEmpty(servicesVersion));
        await SendAsync(socket, "s:ping:" + uniqueId);
        var heartbeat = await ReceiveAsync(socket);
        Assert.AreEqual(ActionConst.Ping, heartbeat.Action);
        Assert.AreEqual(ActionModule.RegisterCenter, heartbeat.Module);
        Assert.AreEqual(servicesVersion, heartbeat.Data);
        // Like the management node, no answer for an unknown instance.
        await SendAsync(socket, "s:ping:unknown-instance");
        Assert.AreEqual(release, (await PingAsync(socket)).Data);
        // As in 1.13.4, any other message is answered with 0.
        await SendAsync(socket, "s:unknown:" + uniqueId);
        Assert.AreEqual("0", await ReceiveTextAsync(socket));

        using (var unregister = await SendJsonAsync(node.Client, HttpMethod.Delete,
                   "/api/registercenter/" + uniqueId, new { serviceId }, AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.OK, unregister.StatusCode, await unregister.Content.ReadAsStringAsync());
        }

        await AssertRegistryReloadAsync(socket);

        // v2 registration and heartbeat authenticate like the 1.x registry API. The location points to the service
        // node the request was sent to.
        var v2Registration = new
        {
            serviceId = $"service-{Guid.NewGuid():N}",
            serviceName = "forwarded-v2",
            ip = "127.0.0.1",
            port = 8081,
            heartBeatMode = "client"
        };
        using (var anonymous = await SendJsonAsync(node.Client, HttpMethod.Post,
                   "/api/v2/service-instances", v2Registration))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, anonymous.StatusCode);
        }

        using var v2Register = await SendJsonAsync(node.Client, HttpMethod.Post,
            "http://service-node:5000/api/v2/service-instances", v2Registration, AppAuthentication());
        Assert.AreEqual(HttpStatusCode.Created, v2Register.StatusCode, await v2Register.Content.ReadAsStringAsync());
        var instanceId = (await V2ApiSiteTestHost.ReadJsonAsync(v2Register)).GetProperty("id").GetString();
        Assert.AreEqual(new Uri($"http://service-node:5000/api/v2/service-instances/{instanceId}"),
            v2Register.Headers.Location);
        await AssertRegistryReloadAsync(socket);

        using (var v2Heartbeat = await SendAsync(node.Client, HttpMethod.Put,
                   $"/api/v2/service-instances/{instanceId}/heartbeat", AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.OK, v2Heartbeat.StatusCode);
            Assert.AreEqual(instanceId,
                (await V2ApiSiteTestHost.ReadJsonAsync(v2Heartbeat)).GetProperty("id").GetString());
        }

        using (var unknown = await SendAsync(node.Client, HttpMethod.Put,
                   "/api/v2/service-instances/unknown-instance/heartbeat", AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
        }

        // The service instance API uses application credentials throughout.
        var admin = V2ApiSiteTestHost.BasicAuthentication("admin", "1");
        using (var wrong = await SendAsync(node.Client, HttpMethod.Get, "/api/v2/service-instances",
                   V2ApiSiteTestHost.BasicAuthentication("admin", "wrong")))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, wrong.StatusCode);
        }

        using (var all = await SendAsync(node.Client, HttpMethod.Get, "/api/v2/service-instances?status=Healthy",
                   AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.OK, all.StatusCode, await all.Content.ReadAsStringAsync());
            Assert.IsTrue((await V2ApiSiteTestHost.ReadJsonAsync(all)).EnumerateArray()
                .Any(x => x.GetProperty("id").GetString() == instanceId));
        }

        using (var byId = await SendAsync(node.Client, HttpMethod.Get, "/api/v2/service-instances/" + instanceId,
                   AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.OK, byId.StatusCode, await byId.Content.ReadAsStringAsync());
            Assert.AreEqual(instanceId, (await V2ApiSiteTestHost.ReadJsonAsync(byId)).GetProperty("id").GetString());
        }

        using (var delete = await SendAsync(node.Client, HttpMethod.Delete, "/api/v2/service-instances/" + instanceId,
                   AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.NoContent, delete.StatusCode, await delete.Content.ReadAsStringAsync());
        }

        await AssertRegistryReloadAsync(socket);
        using (var deleted = await SendAsync(node.Client, HttpMethod.Get, "/api/v2/service-instances/" + instanceId,
                   AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, deleted.StatusCode);
        }

        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    [TestMethod]
    public async Task ServiceNode_AnswersRegistryRequestsWith503_WhileTheManagementNodeCannotBeReached()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        var release = await PublishAsync(management, "value-1");
        var transport = new TestNodeSyncTransport(management.Server);
        using var node = new ServiceNodeTestHost(transport, Token, _snapshotDirectory);
        await WaitUntilReadyAsync(node);
        using var socket = await ConnectAsync(node.Server);
        Assert.AreEqual(release, (await PingAsync(socket)).Data);

        transport.GoOffline();
        using (var register = await SendJsonAsync(node.Client, HttpMethod.Post, "/api/registercenter",
                   new { serviceId = "offline", serviceName = "offline", ip = "127.0.0.1", port = 8080 },
                   AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, register.StatusCode);
            Assert.AreEqual(TimeSpan.FromSeconds(2), register.Headers.RetryAfter?.Delta);
            Assert.AreEqual(RegistryForwarder.UpstreamUnavailableMessage,
                (await V2ApiSiteTestHost.ReadJsonAsync(register)).GetProperty("message").GetString());
        }

        // As on the management node while the registry cannot be used, the heartbeat is not answered.
        await SendAsync(socket, "s:ping:some-service");
        // Configuration is still served from the snapshot over the same connection.
        Assert.AreEqual(release, (await PingAsync(socket)).Data);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    [TestMethod]
    public async Task ServiceNode_ServesTheServiceListFromItsCopy_AlsoWhileTheManagementNodeCannotBeReached()
    {
        using var management = StartManagementNode();
        await AddAppAsync(management);
        var release = await PublishAsync(management, "value-1");
        var transport = new TestNodeSyncTransport(management.Server);
        using var node = new ServiceNodeTestHost(transport, Token, _snapshotDirectory);
        await WaitUntilReadyAsync(node);
        var replica = node.Services.GetRequiredService<ServiceRegistryReplica>();
        await WaitUntilAsync(() => replica.Current != null, "the service list is copied");
        var hub = management.Services.GetRequiredService<NodeSyncHub>();
        await WaitUntilAsync(() => hub.Nodes.Any(x => x.NodeId == node.NodeId), "the service node is connected");
        using var socket = await ConnectAsync(node.Server);
        Assert.AreEqual(release, (await PingAsync(socket)).Data);

        // Changes are announced to the service node, which updates its copy before its clients reload.
        var healthy = await RegisterAsync(management.Client, "healthy");
        await AssertRegistryReloadAsync(socket);
        var unhealthy = await RegisterAsync(management.Client, "unhealthy");
        await AssertRegistryReloadAsync(socket);
        using (var scope = management.Services.CreateScope())
        {
            var serviceInfo = scope.ServiceProvider.GetRequiredService<IServiceInfoService>();
            await serviceInfo.UpdateServiceStatus(await serviceInfo.GetByUniqueIdAsync(unhealthy),
                ServiceStatus.Unhealthy);
            await AssertRegistryReloadAsync(socket);
            // The version the management node answers to heartbeats and the client SDK computes from the list.
            Assert.AreEqual(await serviceInfo.ServicesMD5(), replica.Current.Version);
        }

        string[] paths =
            ["/api/registercenter/services", "/api/registercenter/services/online", "/api/registercenter/services/offline"];
        var expected = new Dictionary<string, string>();
        foreach (var path in paths)
        {
            using var response = await GetAsync(management.Client, path);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, path);
            expected[path] = await response.Content.ReadAsStringAsync();
        }

        StringAssert.Contains(expected[paths[1]], "\"healthy-");
        Assert.DoesNotContain("\"unhealthy-", expected[paths[1]]);
        StringAssert.Contains(expected[paths[2]], "\"unhealthy-");
        Assert.DoesNotContain("\"healthy-", expected[paths[2]]);

        string[] v2Paths =
            ["/api/v2/service-instances", "/api/v2/service-instances?status=healthy", "/api/v2/service-instances?status=0"];
        var v2Expected = new Dictionary<string, (string Body, string ETag)>();
        foreach (var path in v2Paths)
        {
            using var response = await GetAsync(management.Client, path);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, path);
            v2Expected[path] = (await response.Content.ReadAsStringAsync(), response.Headers.ETag?.Tag);
        }

        StringAssert.Contains(v2Expected[v2Paths[0]].Body, $"\"id\":\"{healthy}\"");
        StringAssert.Contains(v2Expected[v2Paths[1]].Body, $"\"id\":\"{healthy}\"");
        Assert.DoesNotContain(unhealthy, v2Expected[v2Paths[1]].Body);
        StringAssert.Contains(v2Expected[v2Paths[2]].Body, $"\"id\":\"{unhealthy}\"");

        // The same answers from the copy, also while the management node cannot be reached. The credentials are
        // checked against the snapshot of the service node.
        transport.GoOffline();
        foreach (var path in paths)
        {
            using var response = await GetAsync(node.Client, path + "/");
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, path);
            Assert.AreEqual("application/json", response.Content.Headers.ContentType?.MediaType, path);
            Assert.AreEqual(expected[path], await response.Content.ReadAsStringAsync(), path);

            using var anonymous = await node.Client.GetAsync(path);
            Assert.AreEqual(HttpStatusCode.Forbidden, anonymous.StatusCode, path);
            using var wrongSecret = await GetAsync(node.Client, path, "wrong");
            Assert.AreEqual(HttpStatusCode.Forbidden, wrongSecret.StatusCode, path);
        }

        foreach (var path in v2Paths)
        {
            using var response = await GetAsync(node.Client, path);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, path);
            Assert.AreEqual(v2Expected[path].Body, await response.Content.ReadAsStringAsync(), path);
            Assert.AreEqual(v2Expected[path].ETag, response.Headers.ETag?.Tag, path);

            using var conditional = new HttpRequestMessage(HttpMethod.Get, path);
            conditional.Headers.Authorization = AppAuthentication();
            conditional.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(v2Expected[path].ETag));
            using var notModified = await node.Client.SendAsync(conditional);
            Assert.AreEqual(HttpStatusCode.NotModified, notModified.StatusCode, path);

            using var anonymous = await node.Client.GetAsync(path);
            Assert.AreEqual(HttpStatusCode.Forbidden, anonymous.StatusCode, path);
        }

        // An invalid filter is left to the management node.
        using (var invalidFilter = await GetAsync(node.Client, "/api/v2/service-instances?status=sleeping"))
        {
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, invalidFilter.StatusCode);
        }

        using (var register = await SendJsonAsync(node.Client, HttpMethod.Post, "/api/registercenter",
                   new { serviceId = "offline", serviceName = "offline", ip = "127.0.0.1", port = 8080 },
                   AppAuthentication()))
        {
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, register.StatusCode);
        }

        // A service removed by the health check reloads the clients of every node; the service node catches up
        // when it can reach the management node again.
        using var managementSocket = await ConnectAsync(management.Server);
        Assert.AreEqual(release, (await PingAsync(managementSocket)).Data);
        using (var scope = management.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IServiceInfoService>().RemoveAsync(healthy);
        }

        await AssertRegistryReloadAsync(managementSocket);
        transport.Offline = false;
        await AssertRegistryReloadAsync(socket);
        using (var services = await GetAsync(node.Client, paths[0]))
        {
            var body = await services.Content.ReadAsStringAsync();
            Assert.DoesNotContain("\"healthy-", body);
            StringAssert.Contains(body, "\"unhealthy-");
        }

        await managementSocket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    [TestMethod]
    public void ServiceRegistryList_ETagCoversTheInstanceIds_AndNotTheDatabaseOrder()
    {
        static ServiceInstanceListItem Item(string id, string serviceId) => new()
        {
            Id = id, ServiceId = serviceId, ServiceName = "demo", Ip = "127.0.0.1", Port = 8080, MetaData = ["a"],
            Status = ServiceStatus.Healthy
        };

        var list = ServiceRegistryList.From([Item("id-1", "svc-b"), Item("id-2", "svc-a")]);
        var reordered = ServiceRegistryList.From([Item("id-2", "svc-a"), Item("id-1", "svc-b")]);
        // Unregistered and registered again with the same data: a new id under the same 1.x version.
        var reregistered = ServiceRegistryList.From([Item("id-1", "svc-b"), Item("id-3", "svc-a")]);

        Assert.AreEqual(list.ETag, reordered.ETag);
        CollectionAssert.AreEqual(list.V2List(null).Body, reordered.V2List(null).Body);
        // The 1.x reads keep the order of the management node's database.
        CollectionAssert.AreNotEqual(list.V1All, reordered.V1All);
        Assert.AreEqual(list.Version, reregistered.Version);
        Assert.AreNotEqual(list.ETag, reregistered.ETag);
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

        using (var anonymous = await management.Client.GetAsync(NodeSyncOptions.RegistryPath))
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        var registered = await RegisterAsync(management.Client, "registry");
        string listETag;
        using (var list = await GetAsync(management.Client, "/api/v2/service-instances"))
        {
            listETag = list.Headers.ETag?.Tag;
            Assert.IsFalse(string.IsNullOrEmpty(listETag));
        }

        // The service list with the instance ids, from which service nodes answer the 1.x and v2 list reads; its
        // ETag is the one of the v2 list.
        using (var registry = await SendWithTokenAsync(management, NodeSyncOptions.RegistryPath, Token))
        {
            Assert.AreEqual(HttpStatusCode.OK, registry.StatusCode);
            Assert.AreEqual(listETag, registry.Headers.ETag?.Tag);
            var entry = (await V2ApiSiteTestHost.ReadJsonAsync(registry)).EnumerateArray().Single();
            Assert.AreEqual(registered, entry.GetProperty("id").GetString());
            Assert.AreEqual("registry", entry.GetProperty("serviceName").GetString());
        }

        foreach (var etag in new[] { listETag, "*" })
        {
            using var notModified = await SendWithTokenAsync(management, NodeSyncOptions.RegistryPath, Token, etag);
            Assert.AreEqual(HttpStatusCode.NotModified, notModified.StatusCode, etag);
        }

        using (var outdated = await SendWithTokenAsync(management, NodeSyncOptions.RegistryPath, Token,
                   "\"outdated\""))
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

        foreach (var path in new[]
                     { NodeSyncOptions.SnapshotPath, NodeSyncOptions.ChannelPath, NodeSyncOptions.RegistryPath })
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

    private static async Task<HttpResponseMessage> SendJsonAsync(HttpClient client, HttpMethod method, string path,
        object body, AuthenticationHeaderValue authorization = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = authorization;
        if (body != null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private static AuthenticationHeaderValue AppAuthentication(string secret = Secret)
    {
        return V2ApiSiteTestHost.BasicAuthentication(AppId, secret);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path,
        AuthenticationHeaderValue authorization)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = authorization;
        return await client.SendAsync(request);
    }

    private static async Task AssertRegistryReloadAsync(WebSocket socket)
    {
        var action = await ReceiveAsync(socket);
        Assert.AreEqual(ActionModule.RegisterCenter, action.Module);
        Assert.AreEqual(ActionConst.Reload, action.Action);
    }

    /// <summary>Registers a service with the 1.x API and returns its unique id.</summary>
    private static async Task<string> RegisterAsync(HttpClient client, string name)
    {
        using var response = await SendJsonAsync(client, HttpMethod.Post, "/api/registercenter", new
        {
            serviceId = $"{name}-{Guid.NewGuid():N}",
            serviceName = name,
            ip = "127.0.0.1",
            port = 8080,
            metaData = new[] { "b", "a" },
            heartBeatMode = "client"
        }, AppAuthentication());
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        return (await V2ApiSiteTestHost.ReadJsonAsync(response)).GetProperty("uniqueId").GetString();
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

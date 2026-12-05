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
using AgileConfig.Server.Apisite;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.Data.Repository.Selector;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace ApiSiteTests;

[TestClass]
[DoNotParallelize]
public class NodeSnapshotIntegrationTests
{
    private const string AppId = "snapshot-app";
    private const string Secret = "snapshot-secret";
    private const string V1Path = "/api/config/app/" + AppId + "?env=DEV";
    private const string V2Path = "/api/v2/applications/" + AppId + "/environments/DEV/published-configurations";

    private string[] _originalEnvironments;

    [TestInitialize]
    public void Initialize()
    {
        _originalEnvironments = ISettingService.EnvironmentList;
    }

    [TestCleanup]
    public void Cleanup()
    {
        ISettingService.EnvironmentList = _originalEnvironments;
    }

    [TestMethod]
    public async Task Snapshot_MatchesTheDatabaseReads_ForInheritedApplications()
    {
        using var host = new V2ApiSiteTestHost();
        await AddAppAsync(host, "base", AppType.Inheritance);
        await AddAppAsync(host, "child", AppType.PRIVATE, "base");
        await PublishAsync(host, "base", "DEV", ("", "shared", "base"), ("db", "host", "base-host"));
        await PublishAsync(host, "child", "DEV", ("", "shared", "child"), ("", "own", "child"));
        await PublishAsync(host, "base", "TEST", ("", "shared", "base-test"));

        await AssertMatchesDatabaseAsync(host, "base", "child");
        var snapshot = host.Services.GetRequiredService<INodeSnapshotStore>().GetRequired();
        CollectionAssert.AreEquivalent(new[] { "db:host=base-host", "own=child", "shared=child" },
            snapshot.GetEntry("child", "DEV").Configs.Select(x => $"{x.FullKey}={x.Value}").ToArray());

        // Disabling the inherited application removes it from clients and from the applications inheriting it.
        using (var scope = host.Services.CreateScope())
        {
            var apps = scope.ServiceProvider.GetRequiredService<IAppService>();
            var inherited = await apps.GetAsync("base");
            inherited.Enabled = false;
            await apps.UpdateAsync(inherited);
        }

        snapshot = host.Services.GetRequiredService<INodeSnapshotStore>().GetRequired();
        Assert.IsNull(snapshot.GetApp("base"));
        CollectionAssert.AreEquivalent(new[] { "own=child", "shared=child" },
            snapshot.GetEntry("child", "DEV").Configs.Select(x => $"{x.FullKey}={x.Value}").ToArray());
        await AssertMatchesDatabaseAsync(host, "child");
    }

    [TestMethod]
    public async Task ManagementNode_ServesClientsFromTheSnapshot_WhileTheDatabaseIsUnavailable()
    {
        using var host = new V2ApiSiteTestHost();
        await AddAppAsync(host, AppId);
        await PublishAsync(host, AppId, "DEV", ("", "key", "value-1"));
        using var socket = await ConnectAsync(host);
        var releaseId = (await PingAsync(socket)).Data;
        Assert.IsFalse(string.IsNullOrEmpty(releaseId));

        var circuit = host.Services.GetRequiredService<DatabaseCircuitRegistry>().Get();
        for (var i = 0; i < 3; i++)
            Assert.Throws<DatabaseUnavailableException>(() => circuit.Execute<int>(() => throw new TimeoutException()));
        using var management = await host.Client.GetAsync("/api/v2/applications");
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, management.StatusCode);

        await AssertClientsAreServedAsync(host, "value-1", releaseId);
        using var wrongSecret = await host.SendAsync(HttpMethod.Get, V1Path,
            authorization: V2ApiSiteTestHost.BasicAuthentication(AppId, "wrong"));
        Assert.AreEqual(HttpStatusCode.Forbidden, wrongSecret.StatusCode);

        // A service registry message needs the database. Its failure must not cost the client its connection.
        await SendAsync(socket, "s:ping:unknown-service");
        Assert.AreEqual(releaseId, (await PingAsync(socket)).Data);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    [TestMethod]
    public async Task ManagementNode_ServesTheSavedSnapshot_WhenRestartedWithoutADatabase()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AgileConfig.NodeSnapshotTests", Guid.NewGuid().ToString("N"));
        try
        {
            string releaseId;
            using (var first = new V2ApiSiteTestHost(configureSettings: x => x["node:snapshotDir"] = directory))
            {
                await AddAppAsync(first, AppId);
                await PublishAsync(first, AppId, "DEV", ("", "key", "value-1"));
                releaseId = first.Services.GetRequiredService<INodeSnapshotStore>().GetRequired()
                    .GetEntry(AppId, "DEV").PublishTimelineId;
            }

            // Nothing from the first process may help the second one.
            ISettingService.EnvironmentList = null;
            var missingDatabase = Path.Combine(directory, "missing", "agile_config.db");
            using var restarted = new V2ApiSiteTestHost(waitForInitialization: false, configureSettings: x =>
            {
                x["node:snapshotDir"] = directory;
                x["db:conn"] = $"Data Source={missingDatabase}";
                x["db:env:TEST:conn"] = $"Data Source={missingDatabase}";
            });

            using var ready = await restarted.Client.GetAsync("/health/ready");
            Assert.AreEqual(HttpStatusCode.OK, ready.StatusCode);
            await AssertClientsAreServedAsync(restarted, "value-1", releaseId);
            // Without an environment in the request the default comes from the snapshot.
            using var defaultEnvironment = await restarted.SendAsync(HttpMethod.Get, "/api/config/app/" + AppId,
                authorization: V2ApiSiteTestHost.BasicAuthentication(AppId, Secret));
            Assert.AreEqual(HttpStatusCode.OK, defaultEnvironment.StatusCode);
            using var socket = await ConnectAsync(restarted);
            Assert.AreEqual(releaseId, (await PingAsync(socket)).Data);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);

            Assert.IsFalse(restarted.Services.GetRequiredService<InitializationState>().IsReady);
            using var management = await restarted.Client.GetAsync("/api/v2/applications");
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, management.StatusCode);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public async Task ReleasesAndRollbacks_UpdateTheSnapshot_AndTellConnectedClientsToReload()
    {
        using var host = new V2ApiSiteTestHost();
        await AddAppAsync(host, AppId);
        await AddAppAsync(host, "other-app");
        var firstRelease = await PublishAsync(host, AppId, "DEV", ("", "key", "value-1"));
        using var socket = await ConnectAsync(host);
        using var other = await ConnectAsync(host, "other-app");
        Assert.AreEqual(firstRelease, (await PingAsync(socket)).Data);

        var secondRelease = await PublishAsync(host, AppId, "DEV", ("", "key", "value-2"));
        var reload = await ReceiveAsync(socket);
        Assert.AreEqual(ActionConst.Reload, reload.Action);
        Assert.AreEqual(ActionModule.ConfigCenter, reload.Module);
        await AssertClientsAreServedAsync(host, "value-2", secondRelease);
        Assert.AreEqual(secondRelease, (await PingAsync(socket)).Data);

        using (var scope = host.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IConfigService>().RollbackAsync(firstRelease, "DEV");
        }

        Assert.AreEqual(ActionConst.Reload, (await ReceiveAsync(socket)).Action);
        await AssertClientsAreServedAsync(host, "value-1", firstRelease);

        // Clients of an application that did not change are left alone: the next thing they see is their own ping.
        Assert.AreEqual(ActionConst.Ping, (await PingAsync(other)).Action);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        await other.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    private static async Task AssertClientsAreServedAsync(V2ApiSiteTestHost host, string value, string releaseId)
    {
        var authorization = V2ApiSiteTestHost.BasicAuthentication(AppId, Secret);

        using var v1 = await host.SendAsync(HttpMethod.Get, V1Path, authorization: authorization);
        Assert.AreEqual(HttpStatusCode.OK, v1.StatusCode, await v1.Content.ReadAsStringAsync());
        Assert.AreEqual(releaseId, v1.Headers.GetValues("publish-time-line-id").Single());
        var v1Config = (await V2ApiSiteTestHost.ReadJsonAsync(v1)).EnumerateArray().Single();
        Assert.AreEqual("key", v1Config.GetProperty("key").GetString());
        Assert.AreEqual(value, v1Config.GetProperty("value").GetString());

        using var v2 = await host.SendAsync(HttpMethod.Get, V2Path, authorization: authorization);
        Assert.AreEqual(HttpStatusCode.OK, v2.StatusCode, await v2.Content.ReadAsStringAsync());
        Assert.AreEqual($"\"{releaseId}\"", v2.Headers.ETag.Tag);
        Assert.AreEqual(value,
            (await V2ApiSiteTestHost.ReadJsonAsync(v2)).EnumerateArray().Single().GetProperty("value").GetString());
    }

    /// <summary>
    ///     Compares the snapshot with the database reads it replaced.
    /// </summary>
    private static async Task AssertMatchesDatabaseAsync(V2ApiSiteTestHost host, params string[] appIds)
    {
        var snapshot = host.Services.GetRequiredService<INodeSnapshotStore>().GetRequired();
        using var scope = host.Services.CreateScope();
        var configs = scope.ServiceProvider.GetRequiredService<IConfigService>();

        foreach (var appId in appIds)
        foreach (var env in new[] { "DEV", "TEST" })
        {
            var entry = snapshot.GetEntry(appId, env);
            var expected = await configs.GetPublishedConfigsByAppIdWithInheritance(appId, env);
            CollectionAssert.AreEquivalent(
                expected.Select(x => (x.Id, x.Group, x.Key, x.Value)).ToArray(),
                entry.Configs.Select(x => (x.Id, x.Group, x.Key, x.Value)).ToArray(), $"{appId} {env}");
            Assert.AreEqual(await configs.GetLastPublishTimelineVirtualIdAsync(appId, env), entry.PublishTimelineId);
            Assert.AreEqual(await configs.AppPublishedConfigsMd5WithInheritance(appId, env), entry.LegacyMd5);
        }
    }

    private static async Task AddAppAsync(V2ApiSiteTestHost host, string appId,
        AppType type = AppType.PRIVATE, params string[] inheritedAppIds)
    {
        using var scope = host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppService>().AddAsync(new App
        {
            Id = appId,
            Name = appId,
            Secret = Secret,
            Enabled = true,
            Type = type,
            CreateTime = DateTime.Now
        }, inheritedAppIds.Length == 0
            ? null
            : inheritedAppIds.Select((x, index) => new AppInheritanced
            {
                Id = Guid.NewGuid().ToString("N"),
                AppId = appId,
                InheritancedAppId = x,
                Sort = index
            }).ToList());
    }

    /// <summary>
    ///     Sets the given configuration items and publishes them. Returns the id of the release.
    /// </summary>
    private static async Task<string> PublishAsync(V2ApiSiteTestHost host, string appId, string env,
        params (string Group, string Key, string Value)[] items)
    {
        using var scope = host.Services.CreateScope();
        var configs = scope.ServiceProvider.GetRequiredService<IConfigService>();
        foreach (var item in items)
        {
            var existing = await configs.GetByAppIdKeyEnv(appId, item.Group, item.Key, env);
            if (existing == null)
            {
                await configs.AddAsync(new Config
                {
                    Id = Guid.NewGuid().ToString("N"),
                    AppId = appId,
                    Env = env,
                    Group = item.Group,
                    Key = item.Key,
                    Value = item.Value,
                    Status = ConfigStatus.Enabled,
                    EditStatus = EditStatus.Add,
                    OnlineStatus = OnlineStatus.WaitPublish,
                    CreateTime = DateTime.Now
                }, env);
            }
            else
            {
                existing.Value = item.Value;
                existing.EditStatus = EditStatus.Edit;
                existing.OnlineStatus = OnlineStatus.WaitPublish;
                await configs.UpdateAsync(existing, env);
            }
        }

        var (published, releaseId) = await configs.Publish(appId, null, "test", "admin", env);
        Assert.IsTrue(published);
        return releaseId;
    }

    private static async Task<WebSocket> ConnectAsync(V2ApiSiteTestHost host, string appId = AppId)
    {
        var client = host.Server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            request.Headers["Authorization"] = V2ApiSiteTestHost.BasicAuthentication(appId, Secret).ToString();
            request.Headers["appid"] = appId;
            request.Headers["env"] = "DEV";
            request.Headers["client-v"] = "1.8.0";
            // The test server has no remote address; the node reads the client address from this header instead.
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
        var buffer = new byte[4096];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
        Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
        return JsonConvert.DeserializeObject<WebsocketAction>(Encoding.UTF8.GetString(buffer, 0, result.Count));
    }
}

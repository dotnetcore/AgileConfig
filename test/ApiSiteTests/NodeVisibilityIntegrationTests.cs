using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Application;
using AgileConfig.Server.Common.Resources;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace ApiSiteTests;

/// <summary>
///     The management node lists itself and the service nodes connected to its node channel, and reaches the
///     configuration clients of every node through it.
/// </summary>
[TestClass]
[DoNotParallelize]
public class NodeVisibilityIntegrationTests
{
    private const string Token = "node-visibility-token";
    private const string AppId = "node-visibility-app";
    private const string Secret = "node-visibility-secret";

    /// <summary>Message size limit of the node channel.</summary>
    private const int MaxNodeMessageBytes = 64 * 1024;

    private static readonly JsonSerializerOptions NodeMessageJson = new(JsonSerializerDefaults.Web);

    private string[] _originalEnvironments;
    private string _snapshotDirectory;

    [TestInitialize]
    public void Initialize()
    {
        _originalEnvironments = ISettingService.EnvironmentList;
        _snapshotDirectory = Path.Combine(Path.GetTempPath(), "AgileConfig.NodeVisibilityTests",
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
    public async Task Nodes_ListTheManagementNodeAndConnectedServiceNodes_UntilTheyDisconnect()
    {
        using var management = await StartManagementNodeAsync();
        var transport = new TestNodeSyncTransport(management.Server);
        // Reports carry the client count; a short interval makes the service node report soon after a client joins.
        using var node = new ServiceNodeTestHost(transport, Token, _snapshotDirectory,
            x => x["node:syncIntervalSeconds"] = "1");
        await WaitUntilReadyAsync(node);
        var directory = management.Services.GetRequiredService<INodeDirectory>();

        using var client = await ConnectClientAsync(node.Server);
        await WaitUntilAsync(() => directory.GetNode(node.NodeId)?.ClientCount == 1,
            "the service node reported its client");

        var nodes = directory.GetNodes();
        Assert.AreEqual(2, nodes.Count);
        var local = nodes[0];
        Assert.AreEqual(NodeRoles.Management, local.Role);
        Assert.IsFalse(string.IsNullOrEmpty(local.Id));
        var managementSnapshot = ManagementSnapshot(management);
        Assert.AreEqual(managementSnapshot.Version, local.SnapshotVersion);
        Assert.AreEqual(managementSnapshot.GeneratedAt, local.SnapshotGeneratedAt);
        Assert.AreEqual(NodeSnapshotFileStore.FileName(managementSnapshot), local.SnapshotFile);
        Assert.AreEqual(0, local.ClientCount);
        Assert.IsNull(local.Address);
        Assert.IsTrue(local.Online);

        var service = nodes[1];
        Assert.AreEqual(node.NodeId, service.Id);
        Assert.AreEqual(NodeRoles.Service, service.Role);
        Assert.AreEqual("127.0.0.2", service.Address);
        Assert.AreEqual(node.Snapshot.Version, service.SnapshotVersion);
        Assert.AreEqual(1, service.ClientCount);
        Assert.IsNotNull(service.ConnectedAt);
        Assert.IsNotNull(service.LastHeartbeatAt);
        Assert.IsNotNull(service.LastReportAt);
        Assert.IsTrue(service.Online);
        Assert.IsNull(service.SnapshotGeneratedAt);
        Assert.IsNull(service.SnapshotFile);

        // The console's node page, the home page chart and the REST APIs show the same list.
        var bearer = await LoginAsync(management);
        var page = await GetJsonAsync(management, "/servernode/all", bearer);
        Assert.IsTrue(page.GetProperty("success").GetBoolean());
        AssertNodes(page.GetProperty("data"), local.Id, node.NodeId);
        var managementRow = page.GetProperty("data")[0];
        Assert.AreEqual(managementSnapshot.GeneratedAt,
            managementRow.GetProperty("snapshotGeneratedAt").GetDateTimeOffset());
        Assert.AreEqual(local.SnapshotFile, managementRow.GetProperty("snapshotFile").GetString());
        var serviceRow = page.GetProperty("data")[1];
        Assert.AreEqual(NodeRoles.Service, serviceRow.GetProperty("role").GetString());
        Assert.AreEqual(node.Snapshot.Version, serviceRow.GetProperty("snapshotVersion").GetString());
        Assert.AreEqual(1, serviceRow.GetProperty("clientCount").GetInt32());

        AssertNodes(await GetJsonAsync(management, "/report/RemoteNodesStatus"), local.Id, node.NodeId);
        Assert.AreEqual(2, (await GetJsonAsync(management, "/report/NodeCount")).GetInt32());
        AssertNodes(await GetJsonAsync(management, "/api/v2/nodes"), local.Id, node.NodeId);
        AssertNodes(await GetJsonAsync(management, "/api/node"), local.Id, node.NodeId);
        var resource = await GetJsonAsync(management, $"/api/v2/nodes/{node.NodeId}");
        Assert.AreEqual(1, resource.GetProperty("clientCount").GetInt32());
        Assert.AreEqual("127.0.0.2", resource.GetProperty("address").GetString());

        transport.GoOffline();
        await WaitUntilAsync(() => directory.GetNodes().Count == 1, "the disconnected service node is dropped");
        AssertNodes((await GetJsonAsync(management, "/servernode/all", bearer)).GetProperty("data"), local.Id);
        AssertNodes(await GetJsonAsync(management, "/api/v2/nodes"), local.Id);
        using var gone = await management.SendAsync(HttpMethod.Get, $"/api/v2/nodes/{node.NodeId}");
        Assert.AreEqual(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [TestMethod]
    public async Task Console_ListsAndReloadsAndDisconnectsTheClientsOfEveryNode()
    {
        using var management = await StartManagementNodeAsync();
        using var node = new ServiceNodeTestHost(new TestNodeSyncTransport(management.Server), Token,
            _snapshotDirectory);
        await WaitUntilReadyAsync(node);
        var directory = management.Services.GetRequiredService<INodeDirectory>();
        await WaitUntilAsync(() => directory.GetNode(node.NodeId) != null, "the service node is listed");
        var localNodeId = directory.GetNodes()[0].Id;

        using var remoteClient = await ConnectClientAsync(node.Server, "remote-client");
        using var localClient = await ConnectClientAsync(management.Server, "local-client");
        var remoteClientId = SingleClientId(node.Services);
        var localClientId = SingleClientId(management.Services);

        // Clients of every node, each with the node it is connected to.
        var all = await GetJsonAsync(management, "/report/SearchServerNodeClients?current=1&pageSize=10");
        Assert.AreEqual(2, all.GetProperty("total").GetInt32());
        var rows = all.GetProperty("data").EnumerateArray()
            .ToDictionary(x => x.GetProperty("id").GetString(), x => x);
        Assert.AreEqual(node.NodeId, rows[remoteClientId].GetProperty("address").GetString());
        Assert.AreEqual("remote-client", rows[remoteClientId].GetProperty("name").GetString());
        Assert.AreEqual(localNodeId, rows[localClientId].GetProperty("address").GetString());
        Assert.AreEqual("local-client", rows[localClientId].GetProperty("name").GetString());

        var remoteOnly = await GetJsonAsync(management,
            $"/report/SearchServerNodeClients?nodeId={node.NodeId}&current=1&pageSize=10");
        Assert.AreEqual(1, remoteOnly.GetProperty("total").GetInt32());
        Assert.AreEqual(remoteClientId, remoteOnly.GetProperty("data")[0].GetProperty("id").GetString());

        // Actions reach the target client on its node, whether that is a service node or the management node.
        var bearer = await LoginAsync(management);
        await AssertSucceedsAsync(management, bearer,
            $"/RemoteServerProxy/Client_Reload?nodeId={node.NodeId}&clientId={remoteClientId}");
        await AssertReceivesAsync(remoteClient, ActionConst.Reload);
        await AssertSucceedsAsync(management, bearer,
            $"/RemoteServerProxy/Client_Reload?nodeId={localNodeId}&clientId={localClientId}");
        await AssertReceivesAsync(localClient, ActionConst.Reload);

        await AssertSucceedsAsync(management, bearer, "/RemoteServerProxy/AllClients_Reload");
        await AssertReceivesAsync(remoteClient, ActionConst.Reload);
        await AssertReceivesAsync(localClient, ActionConst.Reload);

        await AssertSucceedsAsync(management, bearer,
            $"/RemoteServerProxy/AllClients_Reload?nodeId={node.NodeId}");
        await AssertReceivesAsync(remoteClient, ActionConst.Reload);

        await AssertSucceedsAsync(management, bearer,
            $"/RemoteServerProxy/Client_Offline?nodeId={node.NodeId}&clientId={remoteClientId}");
        await AssertReceivesAsync(remoteClient, ActionConst.Offline);
        await AssertSucceedsAsync(management, bearer,
            $"/RemoteServerProxy/Client_Offline?nodeId={localNodeId}&clientId={localClientId}");
        await AssertReceivesAsync(localClient, ActionConst.Offline);

        // The other client heard nothing of the single client actions.
        await PingAsync(localClient);
        await PingAsync(remoteClient);

        // The console endpoints still require a signed-in user.
        using var anonymous = await management.SendAsync(HttpMethod.Post,
            $"/RemoteServerProxy/Client_Reload?nodeId={node.NodeId}&clientId={remoteClientId}",
            authorization: new AuthenticationHeaderValue("Bearer", "invalid"));
        Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [TestMethod]
    public async Task NodeRequests_FailClearly_WhenTheNodeIsUnknownSilentOrGone()
    {
        using var management = await StartManagementNodeAsync();
        var directory = management.Services.GetRequiredService<INodeDirectory>();
        var hub = management.Services.GetRequiredService<NodeSyncHub>();
        var localNodeId = directory.GetNodes()[0].Id;
        var reload = new WebsocketAction { Module = ActionModule.ConfigCenter, Action = ActionConst.Reload };
        var bearer = await LoginAsync(management);

        var watch = Stopwatch.StartNew();
        Assert.AreEqual(NodeOperationError.NodeNotFound,
            (await directory.SendActionAsync("missing-node", NodeClientTarget.All, reload)).Error);
        Assert.AreEqual(NodeOperationError.NodeNotFound, (await directory.GetClientsAsync("missing-node")).Error);
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(2), watch.Elapsed.ToString());
        await AssertFailsAsync(management, bearer, "/RemoteServerProxy/Client_Reload?nodeId=missing-node&clientId=x",
            nameof(Messages.NodeNotFound));
        await AssertFailsAsync(management, bearer, $"/RemoteServerProxy/Client_Reload?nodeId={localNodeId}&clientId=x",
            nameof(Messages.ClientNotFound));

        // A service node that never answers.
        hub.RequestTimeout = TimeSpan.FromMilliseconds(500);
        using var silent = await ConnectNodeChannelAsync(management, "silent-node", 3);
        await WaitUntilAsync(() => directory.GetNode("silent-node")?.ClientCount == 3, "the silent node is listed");
        Assert.AreEqual(NodeOperationError.TimedOut,
            (await directory.SendActionAsync("silent-node", NodeClientTarget.All, reload)).Error);
        await AssertFailsAsync(management, bearer, "/RemoteServerProxy/AllClients_Reload?nodeId=silent-node",
            nameof(Messages.NodeRequestTimedOut));
        // Nodes that cannot be asked are left out of the client list instead of failing it.
        var clients = await GetJsonAsync(management, "/report/SearchServerNodeClients?current=1&pageSize=10");
        Assert.AreEqual(0, clients.GetProperty("total").GetInt32());

        // The silent node got those three requests; they are left unanswered.
        for (var i = 0; i < 3; i++) await ReceiveNodeMessageAsync(silent, NodeSyncMessage.RequestType);

        // A node that disconnects while a request is waiting fails it at once rather than at the timeout.
        hub.RequestTimeout = TimeSpan.FromSeconds(60);
        var pending = directory.GetClientsAsync("silent-node");
        var request = await ReceiveNodeMessageAsync(silent, NodeSyncMessage.RequestType);
        Assert.AreEqual(NodeSyncMessage.ClientsCommand, request.Command);
        watch.Restart();
        silent.Abort();
        var result = await pending.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(NodeOperationError.NodeUnavailable, result.Error);
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), watch.Elapsed.ToString());
        await WaitUntilAsync(() => directory.GetNode("silent-node") == null, "the closed node is dropped");
        Assert.AreEqual(NodeOperationError.NodeNotFound,
            (await directory.SendActionAsync("silent-node", NodeClientTarget.All, reload)).Error);
    }

    [TestMethod]
    public async Task ReconnectedNode_IsListedOnce_AndAskedOnItsNewestConnection()
    {
        using var management = await StartManagementNodeAsync();
        var directory = management.Services.GetRequiredService<INodeDirectory>();

        // Both connections come from the same service node process.
        var instanceId = Guid.NewGuid().ToString("N");
        using var old = await ConnectNodeChannelAsync(management, "reconnecting-node", 1, instanceId);
        await WaitUntilAsync(() => directory.GetNode("reconnecting-node")?.ClientCount == 1, "the node is listed");
        using var newer = await ConnectNodeChannelAsync(management, "reconnecting-node", 2, instanceId);
        await WaitUntilAsync(() => directory.GetNode("reconnecting-node")?.ClientCount == 2,
            "the newer connection is listed");
        Assert.AreEqual(1, directory.GetNodes().Count(x => x.Id == "reconnecting-node"));

        var pending = directory.GetClientsAsync("reconnecting-node");
        var request = await ReceiveNodeMessageAsync(newer, NodeSyncMessage.RequestType);
        await SendNodeMessageAsync(newer, new NodeSyncMessage
        {
            Type = NodeSyncMessage.ResponseType,
            RequestId = request.RequestId,
            Success = true,
            Clients = [new ClientInfo { Id = "client-1", AppId = AppId, Env = "DEV" }]
        });
        var clients = await pending.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsTrue(clients.Succeeded, clients.Error.ToString());
        Assert.AreEqual("reconnecting-node", clients.Value.Single().Address);

        // The old connection closing late does not take the node off the list.
        await old.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        await Task.Delay(300);
        Assert.AreEqual(2, directory.GetNode("reconnecting-node")?.ClientCount);

        await newer.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        await WaitUntilAsync(() => directory.GetNode("reconnecting-node") == null, "the node is dropped");
    }

    [TestMethod]
    public async Task ConfiguredNodeIds_AreUsed_AndAServiceNodeWithTheManagementNodesIdIsRefused()
    {
        using var management = await StartManagementNodeAsync(x => x["node:id"] = "management-1");
        var directory = management.Services.GetRequiredService<INodeDirectory>();
        Assert.AreEqual("management-1", directory.GetNodes()[0].Id);

        using var node = new ServiceNodeTestHost(new TestNodeSyncTransport(management.Server), Token,
            _snapshotDirectory, x => x["node:id"] = " service-1 ");
        Assert.AreEqual("service-1", node.NodeId);
        await WaitUntilAsync(() => directory.GetNode("service-1") != null, "the service node is listed");
        Assert.IsFalse(File.Exists(Path.Combine(_snapshotDirectory, "node-id")));

        // A service node given the management node's id would be taken for the management node itself.
        var errors = new LoggedErrors();
        using var clash = new ServiceNodeTestHost(new TestNodeSyncTransport(management.Server), Token,
            Path.Combine(_snapshotDirectory, "clash"), x => x["node:id"] = "management-1", errors.Register);
        await WaitUntilAsync(
            () => errors.Messages.Any(x => x.Contains("refused service node management-1") &&
                                           x.Contains("the management node's own id")),
            "the service node logs that it was refused");
        // It still serves its clients from the synced snapshot, but is not listed.
        await WaitUntilReadyAsync(clash);
        CollectionAssert.AreEqual(new[] { "management-1", "service-1" },
            directory.GetNodes().Select(x => x.Id).ToArray());
        Assert.AreEqual(NodeRoles.Management, directory.GetNode("management-1").Role);
    }

    [TestMethod]
    public void NodeIdSetting_IsValidated()
    {
        static NodeSyncOptions Options(string id)
        {
            return NodeSyncOptions.From(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string> { ["node:id"] = id }).Build());
        }

        Assert.IsNull(Options(null).NodeId);
        Assert.IsNull(Options("  ").NodeId);
        Assert.AreEqual("agileconfig-node-0", Options(" agileconfig-node-0 ").NodeId);
        Assert.AreEqual("Node_1.example", Options("Node_1.example").NodeId);
        Assert.AreEqual(253, Options(new string('a', 253)).NodeId.Length);
        foreach (var invalid in new[] { "node 1", "-node", "node.", "节点", "node/1", new string('a', 254) })
        {
            var error = Assert.Throws<ArgumentException>(() => Options(invalid), invalid);
            StringAssert.Contains(error.Message, "node:id");
        }

        // An invalid id stops the node from starting.
        Assert.Throws<ArgumentException>(() => new ServiceNodeTestHost(new TestNodeSyncTransport(null), Token,
            _snapshotDirectory, x => x["node:id"] = "node 1"));
    }

    [TestMethod]
    public async Task ServiceNodesSharingAnId_AreRefused_UntilTheNodeHoldingItFallsSilent()
    {
        using var management = await StartManagementNodeAsync();
        var directory = management.Services.GetRequiredService<INodeDirectory>();
        var hub = management.Services.GetRequiredService<NodeSyncHub>();

        using var first = await ConnectNodeChannelAsync(management, "shared-node", 1);
        await WaitUntilAsync(() => directory.GetNode("shared-node")?.ClientCount == 1, "the first node is listed");

        // Another process with the same id, such as a second replica given the same node:id.
        using var second = await ConnectNodeChannelAsync(management, "shared-node", 2);
        var refused = await ReceiveNodeMessageAsync(second, NodeSyncMessage.RefusedType);
        StringAssert.Contains(refused.Error, "already used by another service node");
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
        {
            var closed = await second.ReceiveAsync(new ArraySegment<byte>(new byte[1024]), timeout.Token);
            Assert.AreEqual(WebSocketMessageType.Close, closed.MessageType);
        }

        var listed = directory.GetNodes().Where(x => x.Id == "shared-node").ToList();
        Assert.HasCount(1, listed);
        Assert.AreEqual(1, listed[0].ClientCount);

        // A node that crashed without closing its channel falls silent; once silent for long enough, a restarted
        // process takes the id over and the dead connection is dropped.
        hub.StaleAfter = TimeSpan.FromMilliseconds(500);
        await Task.Delay(TimeSpan.FromMilliseconds(800));
        using var restarted = await ConnectNodeChannelAsync(management, "shared-node", 3);
        await WaitUntilAsync(() => directory.GetNode("shared-node")?.ClientCount == 3,
            "the restarted node is listed");
        await restarted.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        await WaitUntilAsync(() => directory.GetNode("shared-node") == null, "no connection holds the id any more");
    }

    [TestMethod]
    public async Task RegistryChanges_ReloadTheServiceListOfTheManagementNodesClients()
    {
        using var management = await StartManagementNodeAsync();
        using var client = await ConnectClientAsync(management.Server);

        using var register = await management.SendAsync(HttpMethod.Post, "/api/v2/service-instances", new
        {
            serviceId = $"service-{Guid.NewGuid():N}",
            name = "registry-notification",
            ipAddress = "127.0.0.1",
            port = 8080,
            metadata = Array.Empty<string>(),
            heartbeatMode = "client",
            healthCheckUrl = "",
            alarmUrl = ""
        });
        Assert.AreEqual(HttpStatusCode.Created, register.StatusCode, await register.Content.ReadAsStringAsync());

        var action = await ReceiveAsync(client);
        Assert.AreEqual(ActionModule.RegisterCenter, action.Module);
        Assert.AreEqual(ActionConst.Reload, action.Action);
    }

    [TestMethod]
    public void ClientPages_FitTheMessageLimit_AndAlwaysMoveForward()
    {
        var clients = Enumerable.Range(0, 60)
            .Select(i => new ClientInfo { Id = $"client-{i:D3}", AppId = AppId, Name = new string('n', 1000) })
            .Reverse()
            .ToList();

        var ids = new List<string>();
        var pages = 0;
        string after = null;
        do
        {
            var (page, next) = NodeClientRequests.Page(clients, after, NodeClientRequests.PageBudgetBytes);
            Assert.IsTrue(page.Count > 0);
            Assert.IsTrue(ResponseSize(page, next) <= MaxNodeMessageBytes);
            ids.AddRange(page.Select(x => x.Id));
            after = next;
            pages++;
        } while (after != null);

        Assert.IsTrue(pages > 1, "60 KB of clients needs more than one page");
        CollectionAssert.AreEqual(clients.Select(x => x.Id).OrderBy(x => x, StringComparer.Ordinal).ToList(), ids);

        // A client too large for a page on its own is shortened rather than breaking the node channel.
        var huge = new ClientInfo { Id = "huge", AppId = AppId, Name = new string('名', 20000), Tag = "tag" };
        var (single, last) = NodeClientRequests.Page([huge], null, NodeClientRequests.PageBudgetBytes);
        Assert.IsNull(last);
        Assert.AreEqual("huge", single.Single().Id);
        Assert.AreEqual(NodeClientRequests.OversizedFieldLength, single.Single().Name.Length);
        Assert.AreEqual("tag", single.Single().Tag);
        Assert.IsTrue(ResponseSize(single, last) <= MaxNodeMessageBytes);
    }

    /// <summary>
    ///     Size of the response carrying the page, with null fields written too, so an upper bound.
    /// </summary>
    private static int ResponseSize(List<ClientInfo> page, string next)
    {
        return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new NodeSyncMessage
        {
            Type = NodeSyncMessage.ResponseType,
            RequestId = Guid.NewGuid().ToString("N"),
            Command = NodeSyncMessage.ClientsCommand,
            Success = true,
            Clients = page,
            Next = next
        }, NodeMessageJson).Length;
    }

    /// <summary>
    ///     A management node with a node token and a published configuration, so connected clients get no
    ///     further reloads from snapshot changes.
    /// </summary>
    private static async Task<V2ApiSiteTestHost> StartManagementNodeAsync(
        Action<Dictionary<string, string>> configureSettings = null)
    {
        var management = new V2ApiSiteTestHost(configureSettings: x =>
        {
            x["node:token"] = Token;
            configureSettings?.Invoke(x);
        });
        using var scope = management.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppService>().AddAsync(new App
        {
            Id = AppId,
            Name = AppId,
            Secret = Secret,
            Enabled = true,
            Type = AppType.PRIVATE,
            CreateTime = DateTime.Now
        }, null);
        var configs = scope.ServiceProvider.GetRequiredService<IConfigService>();
        await configs.AddAsync(new Config
        {
            Id = Guid.NewGuid().ToString("N"),
            AppId = AppId,
            Env = "DEV",
            Group = "",
            Key = "key",
            Value = "value",
            Status = ConfigStatus.Enabled,
            EditStatus = EditStatus.Add,
            OnlineStatus = OnlineStatus.WaitPublish,
            CreateTime = DateTime.Now
        }, "DEV");
        var (published, _) = await configs.Publish(AppId, null, "test", "admin", "DEV");
        Assert.IsTrue(published);
        await WaitUntilAsync(() => ManagementSnapshot(management).GetEntry(AppId, "DEV") != null,
            "the release is in the management node's snapshot");
        return management;
    }

    private static NodeSnapshot ManagementSnapshot(V2ApiSiteTestHost management)
    {
        return management.Services.GetRequiredService<INodeSnapshotStore>().GetRequired();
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

    private static async Task<AuthenticationHeaderValue> LoginAsync(V2ApiSiteTestHost management)
    {
        using var response = await management.SendAsync(HttpMethod.Post, "/admin/jwt/login",
            new { userName = "admin", password = "1" });
        var login = await V2ApiSiteTestHost.ReadJsonAsync(response);
        return new AuthenticationHeaderValue("Bearer", login.GetProperty("token").GetString());
    }

    private static async Task<JsonElement> GetJsonAsync(V2ApiSiteTestHost management, string path,
        AuthenticationHeaderValue authorization = null)
    {
        using var response = await management.SendAsync(HttpMethod.Get, path, authorization: authorization);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, path);
        return await V2ApiSiteTestHost.ReadJsonAsync(response);
    }

    private static void AssertNodes(JsonElement nodes, params string[] ids)
    {
        CollectionAssert.AreEqual(ids, nodes.EnumerateArray().Select(x => x.GetProperty("id").GetString()).ToList());
        Assert.AreEqual(NodeRoles.Management, nodes[0].GetProperty("role").GetString());
        Assert.IsTrue(nodes.EnumerateArray().All(x => x.GetProperty("online").GetBoolean()));
    }

    private static async Task AssertSucceedsAsync(V2ApiSiteTestHost management, AuthenticationHeaderValue bearer,
        string path)
    {
        using var response = await management.SendAsync(HttpMethod.Post, path, authorization: bearer);
        var result = await V2ApiSiteTestHost.ReadJsonAsync(response);
        Assert.IsTrue(result.GetProperty("success").GetBoolean(), $"{path}: {result}");
    }

    private static async Task AssertFailsAsync(V2ApiSiteTestHost management, AuthenticationHeaderValue bearer,
        string path, string messageName)
    {
        using var response = await management.SendAsync(HttpMethod.Post, path, authorization: bearer);
        var result = await V2ApiSiteTestHost.ReadJsonAsync(response);
        Assert.IsFalse(result.GetProperty("success").GetBoolean(), path);
        // Requests without a language are answered in en-US.
        Assert.AreEqual(Messages.GetString(messageName, CultureInfo.GetCultureInfo("en-US")),
            result.GetProperty("message").GetString(), path);
    }

    private static string SingleClientId(IServiceProvider services)
    {
        return services.GetRequiredService<IWebsocketCollection>().Report().Infos.Single().Id;
    }

    /// <summary>
    ///     A configuration client connected to a node; answered one ping, so the node has registered it.
    /// </summary>
    private static async Task<WebSocket> ConnectClientAsync(TestServer server, string name = null)
    {
        var client = server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            request.Headers["Authorization"] = V2ApiSiteTestHost.BasicAuthentication(AppId, Secret).ToString();
            request.Headers["appid"] = AppId;
            request.Headers["env"] = "DEV";
            request.Headers["client-v"] = "1.8.0";
            request.Headers["X-Forwarded-For"] = "127.0.0.1";
        };
        var query = name == null ? "" : $"?client_name={Uri.EscapeDataString(name)}";
        var socket = await client.ConnectAsync(new Uri($"ws://localhost/ws{query}"), CancellationToken.None);
        await PingAsync(socket);
        return socket;
    }

    private static async Task PingAsync(WebSocket socket)
    {
        await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("c:ping")), WebSocketMessageType.Text,
            true, CancellationToken.None);
        Assert.AreEqual(ActionConst.Ping, (await ReceiveAsync(socket)).Action);
    }

    private static async Task AssertReceivesAsync(WebSocket socket, string action)
    {
        var received = await ReceiveAsync(socket);
        Assert.AreEqual(ActionModule.ConfigCenter, received.Module);
        Assert.AreEqual(action, received.Action);
    }

    private static async Task<WebsocketAction> ReceiveAsync(WebSocket socket)
    {
        return JsonConvert.DeserializeObject<WebsocketAction>(await ReceiveTextAsync(socket));
    }

    private static async Task<string> ReceiveTextAsync(WebSocket socket)
    {
        var buffer = new byte[64 * 1024];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
        Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
        Assert.IsTrue(result.EndOfMessage);
        return Encoding.UTF8.GetString(buffer, 0, result.Count);
    }

    /// <summary>
    ///     A hand-driven service node on the node channel that reports itself and then only answers when told to.
    /// </summary>
    private static async Task<WebSocket> ConnectNodeChannelAsync(V2ApiSiteTestHost management, string nodeId,
        int clientCount, string instanceId = null)
    {
        var client = management.Server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            request.Headers[NodeSyncOptions.TokenHeader] = Token;
            request.Headers["X-Forwarded-For"] = "127.0.0.3";
        };
        var socket = await client.ConnectAsync(new Uri($"ws://localhost{NodeSyncOptions.ChannelPath}"),
            CancellationToken.None);
        await SendNodeMessageAsync(socket, new NodeSyncMessage
        {
            Type = NodeSyncMessage.ReportType,
            NodeId = nodeId,
            InstanceId = instanceId ?? Guid.NewGuid().ToString("N"),
            Version = ManagementSnapshot(management).Version,
            ClientCount = clientCount
        });
        return socket;
    }

    private static Task SendNodeMessageAsync(WebSocket socket, NodeSyncMessage message)
    {
        return socket.SendAsync(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(message, NodeMessageJson),
            WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private static async Task<NodeSyncMessage> ReceiveNodeMessageAsync(WebSocket socket, string type)
    {
        while (true)
        {
            var message =
                System.Text.Json.JsonSerializer.Deserialize<NodeSyncMessage>(await ReceiveTextAsync(socket),
                    NodeMessageJson);
            if (message.Type == type) return message;
        }
    }

    /// <summary>Errors logged by a node.</summary>
    private sealed class LoggedErrors : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages;

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel >= LogLevel.Error;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception,
            Func<TState, Exception, string> formatter)
        {
            if (IsEnabled(logLevel)) _messages.Enqueue(formatter(state, exception));
        }

        public ILogger CreateLogger(string categoryName)
        {
            return this;
        }

        public void Dispose()
        {
        }

        public void Register(IServiceCollection services)
        {
            services.AddSingleton<ILoggerProvider>(this);
        }
    }
}

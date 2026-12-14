using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ApiSiteTests;

[TestClass]
[DoNotParallelize]
public class PortIsolationIntegrationTests
{
    private const string AppId = "port-test-app";
    private const string Secret = "port-test-secret";
    private const string Token = "port-test-node-token";
    private const string V1Config = "api/config/app/" + AppId + "?env=DEV";
    private const string V2Config = "api/v2/applications/" + AppId + "/environments/DEV/published-configurations";
    private string _directory;
    private string[] _originalEnvironments;
    private readonly Dictionary<string, byte[]> _uiFilesToRestore = new();

    [TestInitialize]
    public void Initialize()
    {
        _originalEnvironments = ISettingService.EnvironmentList;
        _directory = Path.Combine(Path.GetTempPath(), "AgileConfig.PortTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_directory, "wwwroot", "ui"));
        File.WriteAllText(Path.Combine(_directory, "wwwroot", "ui", "index.html"), "<html>port-test-ui</html>");
        File.WriteAllText(Path.Combine(_directory, "wwwroot", "ui", "asset.js"), "/* port-test-asset */");
        File.WriteAllText(Path.Combine(_directory, "wwwroot", "public.txt"), "port-test-static");
#if !DEBUG
        // Release UI hosting reads deployed assets beside the assembly, not the test's content root.
        var deployedUi = Path.Combine(AppContext.BaseDirectory, "wwwroot", "ui");
        Directory.CreateDirectory(deployedUi);
        foreach (var name in new[] { "index.html", "asset.js" })
        {
            var path = Path.Combine(deployedUi, name);
            _uiFilesToRestore[path] = File.Exists(path) ? File.ReadAllBytes(path) : null;
            File.Copy(Path.Combine(_directory, "wwwroot", "ui", name), path, true);
        }
#endif
    }

    [TestCleanup]
    public void Cleanup()
    {
        ISettingService.EnvironmentList = _originalEnvironments;
        foreach (var (path, original) in _uiFilesToRestore)
        {
            if (original == null) File.Delete(path);
            else File.WriteAllBytes(path, original);
        }
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UnconfiguredAndEqualPorts_KeepOneSharedListener(bool explicitPorts)
    {
        var (port, _) = FreePorts();
        using var host = StartManagement(explicitPorts ? port : null, explicitPorts ? port : null);
        Assert.HasCount(1, host.Addresses);
        if (explicitPorts) Assert.AreEqual(port, host.Client.BaseAddress.Port);
        await SeedAsync(host);
        using var admin = Client(host.Client.BaseAddress, admin: true);
        using var client = Client(host.Client.BaseAddress);
        foreach (var path in new[] { "ui", "public.txt", "api/v2/applications", "health/status", "health/live", "health/ready" })
            await ExpectAsync(admin, HttpMethod.Get, path, HttpStatusCode.OK);
        await AssertConfigurationsAsync(client);
        await AssertRegistryAsync(client);
        await ExpectAsync(client, HttpMethod.Get, "nodesync/snapshot", HttpStatusCode.OK);
        await AssertWebSocketAsync(client.BaseAddress, "ws");
        await AssertWebSocketAsync(client.BaseAddress, "nodesync/ws");
    }

    [TestMethod]
    public async Task ClientWebSocket_SelectsV2OnlyWhenOffered()
    {
        using var host = StartManagement(null, null);
        await SeedAsync(host);
        var address = host.Client.BaseAddress;
        const string v2 = "agileconfig.v2";
        await AssertWebSocketAsync(address, "ws");
        await AssertWebSocketAsync(address, "ws", null, "AGILECONFIG.V2", "agileconfig.v20");
        await AssertWebSocketAsync(address, "ws", v2, v2);
        await AssertWebSocketAsync(address, "ws", v2, "other", v2, "another");
        await AssertWebSocketAsync(address, "nodesync/ws", null, v2);
    }

    [TestMethod]
    [DataRow("", true)]
    [DataRow("/agile", false)]
    public async Task SplitPorts_IsolateControllersMiddlewareAndWebSockets(string pathBase, bool preview)
    {
        var (adminPort, clientPort) = FreePorts();
        using var host = StartManagement(adminPort, clientPort, pathBase, preview);
        CollectionAssert.AreEquivalent(new[] { adminPort, clientPort },
            host.Addresses.Select(x => new Uri(x).Port).ToArray());
        await SeedAsync(host);
        using var admin = Client(Address(adminPort, pathBase), admin: true);
        using var client = Client(Address(clientPort, pathBase));

        foreach (var path in new[]
                 {
                     "ui", "ui/asset.js", "asset.js", "public.txt", "Home/Sys", "health/status", "api/app",
                     "api/config?appId=" + AppId + "&env=DEV", "api/v2/applications",
                     $"api/v2/applications/{AppId}/environments/DEV/configurations"
                 })
        {
            await ExpectAsync(admin, HttpMethod.Get, path, HttpStatusCode.OK);
            await ExpectAsync(client, HttpMethod.Get, path, HttpStatusCode.NotFound);
        }
        await ExpectAsync(admin, HttpMethod.Get, "swagger/index.html",
            preview ? HttpStatusCode.OK : HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Get, "swagger/index.html", HttpStatusCode.NotFound);
        if (preview) await ExpectAsync(admin, HttpMethod.Get, "swagger/v2/swagger.json", HttpStatusCode.OK);
        await ExpectAsync(client, HttpMethod.Get, "swagger/v2/swagger.json", HttpStatusCode.NotFound);

        await AssertConfigurationsAsync(client);
        foreach (var path in new[] { V1Config, V2Config, "health/live", "health/ready", "nodesync/snapshot", "nodesync/registry" })
        {
            await ExpectAsync(client, HttpMethod.Get, path, HttpStatusCode.OK);
            await ExpectAsync(admin, HttpMethod.Get, path, HttpStatusCode.NotFound);
        }
        await AssertRegistryAsync(client, admin);
        await AssertPreflightAsync(client, V2Config, "GET", HttpStatusCode.NoContent);
        await AssertPreflightAsync(client, "api/registercenter", "POST", HttpStatusCode.NoContent);
        await AssertPreflightAsync(admin, V2Config, "GET", HttpStatusCode.NotFound);
        await AssertPreflightAsync(admin, "api/v2/applications", "POST", HttpStatusCode.NoContent);
        await AssertPreflightAsync(client, "api/v2/applications", "POST", HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Get, "ws", HttpStatusCode.BadRequest);
        await ExpectAsync(client, HttpMethod.Get, "nodesync/ws", HttpStatusCode.BadRequest);
        foreach (var path in new[] { "ws", "nodesync/ws" })
        {
            await AssertWebSocketAsync(client.BaseAddress, path);
            await AssertWebSocketRejectedAsync(admin.BaseAddress, path, HttpStatusCode.NotFound);
        }

        // Headers describe the opposite listener, but cannot change the socket's actual local port.
        SpoofPort(admin, clientPort);
        SpoofPort(client, adminPort);
        await ExpectAsync(admin, HttpMethod.Get, V2Config, HttpStatusCode.NotFound);
        await ExpectAsync(admin, HttpMethod.Get, "nodesync/snapshot", HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Get, "api/v2/applications", HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Get, "public.txt", HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Get, V2Config, HttpStatusCode.OK);

        client.DefaultRequestHeaders.Authorization = V2ApiSiteTestHost.BasicAuthentication(AppId, "wrong");
        await ExpectAsync(client, HttpMethod.Get, V1Config, HttpStatusCode.Forbidden);
        client.DefaultRequestHeaders.Remove(NodeSyncOptions.TokenHeader);
        await ExpectAsync(client, HttpMethod.Get, "nodesync/snapshot", HttpStatusCode.Unauthorized);
        await AssertWebSocketRejectedAsync(client.BaseAddress, "ws", HttpStatusCode.Unauthorized, "wrong");
        await AssertWebSocketRejectedAsync(client.BaseAddress, "nodesync/ws", HttpStatusCode.Unauthorized, "wrong");
    }

    [TestMethod]
    public async Task SplitPorts_RejectWrongListenerBeforeDatabaseInitialization()
    {
        var (adminPort, clientPort) = FreePorts();
        using var host = new V2ApiSiteTestHost(useKestrel: true, contentRoot: _directory,
            waitForInitialization: false, configureSettings: settings =>
            {
                settings["admin_port"] = adminPort.ToString();
                settings["client_port"] = clientPort.ToString();
                settings["db:conn"] = $"Data Source={Path.Combine(_directory, "missing", "db.sqlite")}";
            });
        using var admin = Client(Address(adminPort), admin: true);
        using var client = Client(Address(clientPort));
        await ExpectAsync(admin, HttpMethod.Get, V1Config, HttpStatusCode.NotFound);
        await ExpectAsync(admin, HttpMethod.Post, "api/registercenter", HttpStatusCode.NotFound, new { });
        await ExpectAsync(admin, HttpMethod.Get, "nodesync/snapshot", HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Get, "api/v2/applications", HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Get, "health/status", HttpStatusCode.NotFound);
        await ExpectAsync(admin, HttpMethod.Get, "ui", HttpStatusCode.OK);
        await ExpectAsync(admin, HttpMethod.Get, "health/status", HttpStatusCode.OK);
        await ExpectAsync(client, HttpMethod.Get, "health/live", HttpStatusCode.OK);
        await ExpectAsync(client, HttpMethod.Get, "health/ready", HttpStatusCode.ServiceUnavailable);
        await ExpectAsync(client, HttpMethod.Get, V1Config, HttpStatusCode.ServiceUnavailable);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ServiceNode_OnlyBindsClientPort_AndSyncsAndForwardsOverPrivateUpstream(bool equalPorts)
    {
        var (adminPort, clientPort) = FreePorts();
        using var management = StartManagement(adminPort, clientPort, "/agile");
        await SeedAsync(management);
        var (nodePort, _) = FreePorts();
        // A distinct adminPort is already bound by management: opening it again would fail startup.
        using var node = new ServiceNodeTestHost(null, Token, Path.Combine(_directory, "node"), settings =>
        {
            settings["admin_port"] = (equalPorts ? nodePort : adminPort).ToString();
            settings["client_port"] = nodePort.ToString();
            settings["node:upstream"] = Address(clientPort, "/agile").ToString();
            settings["pathBase"] = "/edge";
        }, useKestrel: true);
        CollectionAssert.AreEqual(new[] { nodePort }, node.Addresses.Select(x => new Uri(x).Port).ToArray());
        await node.Services.GetRequiredService<INodeSnapshotStore>().Ready.WaitAsync(TimeSpan.FromSeconds(20));
        await WaitUntilAsync(() => management.Services.GetRequiredService<NodeSyncHub>().Nodes.Any());
        await WaitUntilAsync(() => node.Services.GetRequiredService<ServiceRegistryReplica>().Current != null);
        using var client = Client(Address(nodePort, "/edge"));
        await AssertConfigurationsAsync(client);
        await AssertRegistryAsync(client);
        await AssertPreflightAsync(client, V2Config, "GET", HttpStatusCode.NoContent);
        await AssertPreflightAsync(client, "api/registercenter", "POST", HttpStatusCode.NoContent);
        await AssertPreflightAsync(client, "api/v2/applications", "POST", HttpStatusCode.NotFound);
        await AssertWebSocketAsync(client.BaseAddress, "ws");
        foreach (var path in new[] { "health/live", "health/ready", "health/status" })
            await ExpectAsync(client, HttpMethod.Get, path, HttpStatusCode.OK);
        foreach (var path in new[] { "ui", "public.txt", "swagger/index.html", "api/config?appId=" + AppId,
                     "api/v2/applications", "nodesync/snapshot", "nodesync/registry", "nodesync/ws" })
            await ExpectAsync(client, HttpMethod.Get, path, HttpStatusCode.NotFound);
        await AssertWebSocketRejectedAsync(client.BaseAddress, "nodesync/ws", HttpStatusCode.NotFound);
    }

    private V2ApiSiteTestHost StartManagement(int? admin, int? client, string pathBase = "", bool preview = false) =>
        new(previewMode: preview, useKestrel: true, contentRoot: _directory, configureSettings: settings =>
        {
            settings["admin_port"] = admin?.ToString();
            settings["client_port"] = client?.ToString();
            settings["node:token"] = Token;
            settings["pathBase"] = pathBase;
        });

    private static Uri Address(int port, string pathBase = "") => new($"http://127.0.0.1:{port}{pathBase}/");

    private static HttpClient Client(Uri address, bool admin = false)
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = address };
        client.DefaultRequestHeaders.Authorization = admin
            ? V2ApiSiteTestHost.BasicAuthentication("admin", "1")
            : V2ApiSiteTestHost.BasicAuthentication(AppId, Secret);
        client.DefaultRequestHeaders.Add(NodeSyncOptions.TokenHeader, Token);
        return client;
    }

    private static void SpoofPort(HttpClient client, int port)
    {
        client.DefaultRequestHeaders.Host = $"127.0.0.1:{port}";
        client.DefaultRequestHeaders.Add("X-Forwarded-Port", port.ToString());
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", $"127.0.0.1:{port}");
        client.DefaultRequestHeaders.Add("Forwarded", $"host=\"127.0.0.1:{port}\";proto=https");
    }

    private static async Task SeedAsync(V2ApiSiteTestHost host)
    {
        using var scope = host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppService>().AddAsync(new App
        {
            Id = AppId, Name = AppId, Secret = Secret, Enabled = true, Type = AppType.PRIVATE,
            CreateTime = DateTime.Now
        }, null);
        var configs = scope.ServiceProvider.GetRequiredService<IConfigService>();
        await configs.AddAsync(new Config
        {
            Id = Guid.NewGuid().ToString("N"), AppId = AppId, Env = "DEV", Group = "", Key = "key",
            Value = "port-test-value", Status = ConfigStatus.Enabled, EditStatus = EditStatus.Add,
            OnlineStatus = OnlineStatus.WaitPublish, CreateTime = DateTime.Now
        }, "DEV");
        var (published, _) = await configs.Publish(AppId, null, "port-test", "admin", "DEV");
        Assert.IsTrue(published);
    }

    private static async Task AssertConfigurationsAsync(HttpClient client)
    {
        foreach (var path in new[] { V1Config, V2Config })
        {
            using var response = await client.GetAsync(path);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
            var json = await V2ApiSiteTestHost.ReadJsonAsync(response);
            Assert.AreEqual("port-test-value", json.EnumerateArray().Single().GetProperty("value").GetString());
        }
    }

    private static async Task AssertRegistryAsync(HttpClient client, HttpClient forbiddenAdmin = null)
    {
        foreach (var v2 in new[] { false, true })
        {
            var root = v2 ? "api/v2/service-instances" : "api/registercenter";
            var payload = new { serviceId = Guid.NewGuid().ToString("N"), serviceName = "port-test",
                ip = "127.0.0.1", port = 8080, heartBeatMode = "client" };
            using var registered = await client.PostAsJsonAsync(root, payload);
            Assert.AreEqual(v2 ? HttpStatusCode.Created : HttpStatusCode.OK, registered.StatusCode,
                await registered.Content.ReadAsStringAsync());
            var id = (await V2ApiSiteTestHost.ReadJsonAsync(registered)).GetProperty(v2 ? "id" : "uniqueId").GetString();
            if (v2)
            {
                Assert.AreEqual(client.BaseAddress.Authority, registered.Headers.Location.Authority);
                await ExpectAsync(client, HttpMethod.Get, root + "/" + id, HttpStatusCode.OK);
            }
            var list = v2 ? root : root + "/services";
            await ExpectAsync(client, HttpMethod.Get, list, HttpStatusCode.OK);
            var heartbeatMethod = v2 ? HttpMethod.Put : HttpMethod.Post;
            var heartbeatPath = v2 ? root + "/" + id + "/heartbeat" : root + "/heartbeat";
            await ExpectAsync(client, heartbeatMethod, heartbeatPath, HttpStatusCode.OK, new { uniqueId = id });
            if (forbiddenAdmin != null)
            {
                foreach (var (method, path, body) in new (HttpMethod, string, object)[]
                         { (HttpMethod.Post, root, payload), (HttpMethod.Get, list, null),
                             (heartbeatMethod, heartbeatPath, new { uniqueId = id }),
                             (HttpMethod.Delete, root + "/" + id, payload) })
                    await ExpectAsync(forbiddenAdmin, method, path, HttpStatusCode.NotFound, body);
            }
            await ExpectAsync(client, HttpMethod.Delete, root + "/" + id,
                v2 ? HttpStatusCode.NoContent : HttpStatusCode.OK, payload);
        }
    }

    private static async Task ExpectAsync(HttpClient client, HttpMethod method, string path,
        HttpStatusCode expected, object body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (path == "asset.js") request.Headers.Referrer = new Uri(client.BaseAddress, "ui");
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        Assert.AreEqual(expected, response.StatusCode,
            $"{method} {client.BaseAddress}{path}: {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task AssertPreflightAsync(HttpClient client, string path, string method,
        HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", "https://client.example");
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "authorization");
        using var response = await client.SendAsync(request);
        Assert.AreEqual(expected, response.StatusCode, $"OPTIONS {client.BaseAddress}{path}");
        Assert.AreEqual(expected == HttpStatusCode.NoContent,
            response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private static ClientWebSocket Socket(string credential = null)
    {
        var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        socket.Options.SetRequestHeader("Authorization",
            V2ApiSiteTestHost.BasicAuthentication(AppId, credential ?? Secret).ToString());
        socket.Options.SetRequestHeader(NodeSyncOptions.TokenHeader, credential ?? Token);
        socket.Options.SetRequestHeader("client-v", "1.8.0");
        return socket;
    }

    private static async Task AssertWebSocketAsync(Uri address, string path, string expectedProtocol = null,
        params string[] offeredProtocols)
    {
        using var socket = Socket();
        foreach (var protocol in offeredProtocols) socket.Options.AddSubProtocol(protocol);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(new UriBuilder(new Uri(address, path)) { Scheme = "ws" }.Uri, timeout.Token);
        Assert.AreEqual(expectedProtocol, socket.SubProtocol);
        if (path == "ws")
            await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("c:ping")),
                WebSocketMessageType.Text, true, timeout.Token);
        var buffer = new byte[8192];
        var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
        Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
        StringAssert.Contains(Encoding.UTF8.GetString(buffer, 0, result.Count),
            path == "ws" ? "ping" : "snapshot");
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
    }

    private static async Task AssertWebSocketRejectedAsync(Uri address, string path, HttpStatusCode status,
        string credential = null)
    {
        using var socket = Socket(credential);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<WebSocketException>(() =>
            socket.ConnectAsync(new UriBuilder(new Uri(address, path)) { Scheme = "ws" }.Uri, timeout.Token));
        Assert.AreEqual(status, socket.HttpStatusCode);
    }

    private static (int, int) FreePorts()
    {
        using var first = new TcpListener(IPAddress.Loopback, 0);
        using var second = new TcpListener(IPAddress.Loopback, 0);
        first.Start();
        second.Start();
        return (((IPEndPoint)first.LocalEndpoint).Port, ((IPEndPoint)second.LocalEndpoint).Port);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!condition()) await Task.Delay(25, timeout.Token);
    }
}

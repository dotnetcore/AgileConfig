using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite;
using AgileConfig.Server.Common;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Data.Freesql;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ApiSiteTests;

internal sealed class V2ApiSiteTestHost : IDisposable
{
    private readonly string _tempDirectory;
    private readonly TestServer _server;
    private readonly IWebHost _host;

    public V2ApiSiteTestHost(bool previewMode = false,
        Action<IServiceCollection> configureServices = null, bool waitForInitialization = true,
        Action<Dictionary<string, string>> configureSettings = null, bool useKestrel = false,
        string contentRoot = null)
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "AgileConfig.V2ApiSiteTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);

        var dbPath = Path.Combine(_tempDirectory, "agile_config.db");
        var testDbPath = Path.Combine(_tempDirectory, "agile_config_test.db");
        contentRoot ??= Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "AgileConfig.Server.Apisite"));

        var settings = new Dictionary<string, string>
        {
            ["urls"] = "http://127.0.0.1:0",
            ["saPassword"] = "1",
            ["defaultApp"] = "",
            ["preview_mode"] = previewMode.ToString(),
            ["alwaysTrustSsl"] = "false",
            ["serviceHealthCheckInterval"] = "60",
            ["serviceUnhealthInterval"] = "60",
            ["removeServiceInterval"] = "0",
            ["pathBase"] = "",
            ["db:provider"] = "sqlite",
            ["db:conn"] = $"Data Source={dbPath}",
            ["db:env:TEST:provider"] = "sqlite",
            ["db:env:TEST:conn"] = $"Data Source={testDbPath}",
            ["node:snapshotDir"] = Path.Combine(_tempDirectory, "snapshot"),
            ["otlp:instanceId"] = "",
            ["otlp:logs:endpoint"] = "",
            ["otlp:logs:headers"] = "",
            ["otlp:logs:protocol"] = "http",
            ["otlp:traces:endpoint"] = "",
            ["otlp:traces:headers"] = "",
            ["otlp:traces:protocol"] = "http",
            ["otlp:metrics:endpoint"] = "",
            ["otlp:metrics:headers"] = "",
            ["otlp:metrics:protocol"] = "http",
            ["SSO:enabled"] = "false",
            ["SSO:loginButtonText"] = "",
            ["JwtSetting:Issuer"] = "agileconfig.admin",
            ["JwtSetting:Audience"] = "agileconfig.admin",
            ["JwtSetting:ExpireSeconds"] = "86400"
        };
        configureSettings?.Invoke(settings);

        Global.Config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        Global.LoggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Warning));

        var builder = new WebHostBuilder()
            .UseEnvironment("Development")
            .UseContentRoot(contentRoot)
            .UseConfiguration(Global.Config)
            .ConfigureLogging(logging => logging.ClearProviders())
            .UseStartup<Startup>();

        if (configureServices != null) builder.ConfigureTestServices(configureServices);
        if (useKestrel)
        {
            _host = builder.UseKestrel(ListenerPorts.ConfigureKestrel).Build();
            _host.Start();
        }
        else
            _server = new TestServer(builder);
        if (waitForInitialization)
        {
            Services.GetRequiredService<InitializationState>().Ready
                .WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            InitializeSystemData();
            // Configuration clients are served from the snapshot, which is first built right after initialization.
            Services.GetRequiredService<INodeSnapshotStore>().Ready
                .WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        }

        Client = useKestrel
            ? new HttpClient
            {
                BaseAddress = new Uri(_host.ServerFeatures.Get<IServerAddressesFeature>().Addresses.First()
                    .Replace("[::]", "127.0.0.1"))
            }
            : _server.CreateClient();
        Client.DefaultRequestHeaders.Authorization = BasicAuthentication("admin", "1");
    }

    public HttpClient Client { get; }
    public TestServer Server => _server;
    public IServiceProvider Services => _server?.Services ?? _host.Services;
    public string[] Addresses => _host.ServerFeatures.Get<IServerAddressesFeature>().Addresses.ToArray();

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object body = null,
        AuthenticationHeaderValue authorization = null,
        string etag = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (authorization != null) request.Headers.Authorization = authorization;
        if (etag != null) request.Headers.TryAddWithoutValidation("If-None-Match", etag);

        if (body != null)
        {
            var json = JsonSerializer.Serialize(body);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await Client.SendAsync(request);
    }

    public static AuthenticationHeaderValue BasicAuthentication(string username, string password)
    {
        return new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}")));
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(content);
        return document.RootElement.Clone();
    }

    public void Dispose()
    {
        Client.Dispose();
        _server?.Dispose();
        _host?.Dispose();

        try
        {
            if (Directory.Exists(_tempDirectory)) Directory.Delete(_tempDirectory, true);
        }
        catch
        {
        }
    }

    private void InitializeSystemData()
    {
        var freeSqlFactory = Services.GetRequiredService<IFreeSqlFactory>();
        var initializationService = Services.GetRequiredService<ISystemInitializationService>();

        _ = freeSqlFactory.Create();
        _ = freeSqlFactory.Create("TEST");

        initializationService.TryInitDefaultEnvironment();
        initializationService.TryInitJwtSecret();
        initializationService.TryInitSystemRolesAndPermissions().GetAwaiter().GetResult();
        initializationService.TryInitSaPassword();
    }
}

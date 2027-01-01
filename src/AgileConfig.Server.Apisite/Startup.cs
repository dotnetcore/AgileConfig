using System;
using System.IO;
using System.Net;
using System.Net.Http;
using AgileConfig.Server.Apisite.Metrics;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Apisite.UIExtension;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Apisite.Application;
using AgileConfig.Server.Application;
using AgileConfig.Server.Application.Configurations;
using AgileConfig.Server.Common;
using AgileConfig.Server.Common.EventBus;
using AgileConfig.Server.Common.RestClient;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Data.Freesql;
using AgileConfig.Server.Data.Repository.Selector;
using AgileConfig.Server.IService;
using AgileConfig.Server.OIDC;
using AgileConfig.Server.Service;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using OpenTelemetry.Resources;

namespace AgileConfig.Server.Apisite;

public class Startup
{
    private readonly ILoggerFactory _loggerFactory;

    public Startup(IConfiguration configuration, ILoggerFactory loggerFactory)
    {
        Configuration = configuration;
        _loggerFactory = loggerFactory;
        Global.LoggerFactory = loggerFactory;

        SetTrustSSL(configuration);
    }

    public IConfiguration Configuration { get; }

    /// <summary>
    ///     A node with <c>node:upstream</c> is a service node: it has no database and only serves configuration
    ///     clients from the snapshot it syncs from the management node.
    /// </summary>
    private bool IsServiceNode => NodeSyncOptions.IsServiceNodeConfiguration(Configuration);

    private static bool IsTrustSSL(IConfiguration configuration)
    {
        var alwaysTrustSsl = configuration["alwaysTrustSsl"];
        if (!string.IsNullOrEmpty(alwaysTrustSsl) && alwaysTrustSsl.ToLower() == "true") return true;

        return false;
    }

    private static void SetTrustSSL(IConfiguration configuration)
    {
        if (IsTrustSSL(configuration))
            ServicePointManager.ServerCertificateValidationCallback += (sender, cert, chain, sslPolicyErrors) => true;
    }

    // This method gets called by the runtime. Use this method to add services to the container.
    public void ConfigureServices(IServiceCollection services)
    {
        var nodeOptions = NodeSyncOptions.From(Configuration);
        services.AddSingleton(nodeOptions);
        services.AddSingleton(ListenerPorts.From(Configuration));
        services.AddDefaultHttpClient(IsTrustSSL(Configuration));
        services.AddCors();

        // Registered as instances so every service provider built from this collection (the event bus builds its
        // own) shares one snapshot and one set of connected clients.
        services.AddSingleton<INodeSnapshotStore>(new NodeSnapshotStore());
        var websockets = new WebsocketCollection();
        services.AddSingleton<IWebsocketCollection>(websockets);
        services.AddSingleton(sp => new NodeSnapshotFileStore(Path.GetFullPath(
            Configuration["node:snapshotDir"] is { Length: > 0 } directory ? directory : "data/snapshot",
            sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath)));
        services.AddSingleton<NodeSnapshotSyncState>();
        services.AddSingleton<NodeIdentity>();

        if (nodeOptions.IsServiceNode)
            ConfigureServiceNodeServices(services, nodeOptions);
        else
            ConfigureManagementNodeServices(services, websockets);

        services.AddMeterService();

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(Program.AppName,
                null, null, string.IsNullOrEmpty(Appsettings.OtlpInstanceId), Appsettings.OtlpInstanceId))
            .AddOtlpTraces()
            .AddOtlpMetrics();

        services.AddLocalization(options => options.ResourcesPath = "Resources");
    }

    private void ConfigureManagementNodeServices(IServiceCollection services, WebsocketCollection websockets)
    {
        services.AddRestClient();

        services.AddMemoryCache();
        services.AddHttpContextAccessor();

        services.AddMvc().AddRazorRuntimeCompilation().AddControllersAsServices();

        if (Appsettings.IsPreviewMode) AddSwaggerService(services);
        services.AddTinyEventBus();

        services.AddEnvAccessor();
        services.AddDbConfigInfoFactory();
        services.AddFreeSqlFactory();
        // Add freesqlRepositories or other repositories
        services.AddRepositories();

        services.AddBusinessServices();
        services.AddApplicationServices();
        services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();
        services.AddSingleton<IPreviewModeAccessor, AppsettingsPreviewModeAccessor>();

        services.ConfigureOptions<ConfigureJwtBearerOptions>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        services.AddSingleton<InitializationState>();
        var hub = new NodeSyncHub(_loggerFactory.CreateLogger<NodeSyncHub>());
        services.AddSingleton(hub);
        // Registry changes reload the service list of the clients of service nodes too.
        services.AddSingleton<IClientBroadcaster>(new NodeClientBroadcaster(websockets, hub,
            _loggerFactory.CreateLogger<NodeClientBroadcaster>()));
        services.AddSingleton<NodeSnapshotRefresher>();
        services.AddSingleton<INodeSnapshotRefresher>(sp => sp.GetRequiredService<NodeSnapshotRefresher>());
        services.AddSingleton<INodeDirectory, NodeDirectory>();
        services.AddHostedService<NodeSnapshotService>();
        services.AddHostedService<InitService>();
        services.AddHostedService<RegistryMonitorService>();
        services.AddAntiforgery(o => o.SuppressXFrameOptionsHeader = true);

        services.AddOIDC();
    }

    private void ConfigureServiceNodeServices(IServiceCollection services, NodeSyncOptions nodeOptions)
    {
        services.AddControllers().ConfigureApplicationPartManager(manager =>
            manager.FeatureProviders.Add(new ServiceNodeControllerFeatureProvider()));

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAppBasicAuthService, AppBasicAuthService>();
        services.AddScoped<IPublishedConfigurationQueryService, PublishedConfigurationQueryService>();

        services.AddSingleton(sp => new NodeSyncStatus(nodeOptions,
            sp.GetRequiredService<NodeSnapshotFileStore>().Directory, sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<NodeSyncStatus>>()));
        services.AddSingleton<INodeSyncTransport>(sp =>
            new HttpNodeSyncTransport(sp.GetRequiredService<IHttpClientFactory>(), IsTrustSSL(Configuration)));
        services.AddSingleton<ServiceRegistryReplica>();
        services.AddSingleton<NodeSyncClient>();
        services.AddHostedService(sp => sp.GetRequiredService<NodeSyncClient>());
        services.AddSingleton<RegistryForwarder>();
    }

    // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
    public void Configure(IApplicationBuilder app, IWebHostEnvironment env, IServiceProvider serviceProvider)
    {
        var basePath = Configuration["pathBase"];
        if (!string.IsNullOrWhiteSpace(basePath)) app.UsePathBase(basePath);

        app.UseRequestLocalization(options =>
        {
            var cultures = new[] { "en-US", "zh-CN" };

            options.DefaultRequestCulture = new RequestCulture(cultures[0]);
            options.AddSupportedCultures(cultures);
            options.AddSupportedUICultures(cultures);
            options.SetDefaultCulture(cultures[0]);

            // Configure request culture providers
            options.RequestCultureProviders.Insert(0, new QueryStringRequestCultureProvider());
            options.RequestCultureProviders.Insert(1, new AcceptLanguageHeaderRequestCultureProvider());
        });

        if (env.IsDevelopment())
            app.UseDeveloperExceptionPage();
        else
            app.UseMiddleware<ExceptionHandlerMiddleware>();

        if (IsServiceNode)
            ConfigureServiceNode(app);
        else
            ConfigureManagementNode(app);
    }

    private static void ConfigureManagementNode(IApplicationBuilder app)
    {
        var ports = app.ApplicationServices.GetRequiredService<ListenerPorts>();
        app.UseRouting();
        app.UseMiddleware<PortIsolationMiddleware>();
        app.UseWhen(context => ports.ServesAdmin(context.Connection.LocalPort), admin =>
        {
            if (Appsettings.IsPreviewMode) AddSwaggerMiddleWare(admin);
            admin.UseMiddleware<ReactUiMiddleware>();
        });

        UseAnyCors(app);
        app.UseWhen(context => ports.ServesAdmin(context.Connection.LocalPort), admin => admin.UseStaticFiles());
        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(60)
        });
        // Before the database check: service nodes sync from the snapshot, not from the database.
        app.UseMiddleware<NodeSyncMiddleware>();
        app.UseMiddleware<DatabaseAvailabilityMiddleware>();
        app.UseMiddleware<WebsocketHandlerMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseEndpoints(endpoints =>
        {
            // Apply preflight metadata to attribute routes as well as the conventional admin routes.
            endpoints.MapControllers().RequireCors(AllowAnyCors);
            endpoints.MapDefaultControllerRoute();
        });
    }

    private static void ConfigureServiceNode(IApplicationBuilder app)
    {
        // On the management node the meter is started by InitService.
        if (!string.IsNullOrEmpty(Appsettings.OtlpMetricsEndpoint))
            app.ApplicationServices.GetRequiredService<IMeterService>().Start();

        app.UseRouting();
        app.UseMiddleware<PortIsolationMiddleware>();
        UseAnyCors(app);
        app.UseMiddleware<DatabaseAvailabilityMiddleware>();
        app.UseMiddleware<ServiceNodeRegistryMiddleware>();
        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(60)
        });
        app.UseMiddleware<WebsocketHandlerMiddleware>();
        app.UseEndpoints(endpoints => { endpoints.MapControllers().RequireCors(AllowAnyCors); });
    }

    private static void UseAnyCors(IApplicationBuilder app)
    {
        app.UseCors(AllowAnyCors);
    }

    private static void AllowAnyCors(CorsPolicyBuilder policy)
    {
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader();
    }

    private void AddSwaggerService(IServiceCollection services)
    {
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "AgileConfig API", Version = "v1" });
            c.SwaggerDoc("v2", new OpenApiInfo { Title = "AgileConfig API", Version = "v2" });
            c.DocInclusionPredicate((documentName, apiDescription) =>
            {
                var path = apiDescription.RelativePath ?? string.Empty;
                var isV2 = path.StartsWith("api/v2/", StringComparison.OrdinalIgnoreCase);
                return documentName == (isV2 ? "v2" : "v1");
            });
            var basePath = Path.GetDirectoryName(typeof(Program).Assembly.Location);
            var xmlPath = Path.Combine(basePath, "AgileConfig.Server.Apisite.xml");
            c.IncludeXmlComments(xmlPath);
        });
    }

    private static void AddSwaggerMiddleWare(IApplicationBuilder app)
    {
        app.UseSwagger();
        app.UseSwaggerUI(c =>
        {
            c.SwaggerEndpoint("v2/swagger.json", "AgileConfig API V2");
            c.SwaggerEndpoint("v1/swagger.json", "AgileConfig API V1");
        });
    }
}

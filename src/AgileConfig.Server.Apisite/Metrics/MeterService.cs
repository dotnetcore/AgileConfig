using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Application;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.ResourceMonitoring;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.Metrics;

public class MeterService : IMeterService
{
    public const string MeterName = "AgileConfigMeter";

    private const int _checkInterval = 5;

    private readonly IAppService _appService;
    private readonly IWebsocketCollection _clients;
    private readonly IConfigService _configService;
    private readonly INodeDirectory _nodeDirectory;
    private readonly IResourceMonitor _resourceMonitor;
    private readonly IServiceInfoService _serviceInfoService;

    private readonly IServiceScope _serviceScope;
    private readonly INodeSnapshotStore _snapshotStore;
    private readonly NodeSnapshotSyncState _syncState;
    private readonly NodeSyncStatus _syncStatus;

    private int _appCount;
    private int _clientCount;
    private int _configCount;
    private double _cpuUsed;
    private long _memoryUsed;
    private int _serverNodeCount;
    private int _serviceCount;

    static MeterService()
    {
        AgileConfigMeter = new Meter(MeterName, "1.0");
    }

    public MeterService(IServiceScopeFactory sf, INodeSnapshotStore snapshotStore, IWebsocketCollection clients,
        NodeSnapshotSyncState syncState = null, NodeSyncStatus syncStatus = null)
    {
        _snapshotStore = snapshotStore;
        _clients = clients;
        _syncState = syncState;
        _syncStatus = syncStatus;
        _serviceScope = sf.CreateScope();
        var sp = _serviceScope.ServiceProvider;

        // These are null on a service node, which has no database.
        _appService = sp.GetService<IAppService>();
        _configService = sp.GetService<IConfigService>();
        _nodeDirectory = sp.GetService<INodeDirectory>();
        _serviceInfoService = sp.GetService<IServiceInfoService>();
        try
        {
            _resourceMonitor = sp.GetService<IResourceMonitor>();
        }
        catch
        {
            var logger = sp.GetService<ILoggerFactory>().CreateLogger<MeterService>();
            logger.LogWarning(
                "Failed to get IResourceMonitor, maybe you are using cgroups v2, currently is not supported.");
        }

        AppGauge = AgileConfigMeter.CreateObservableGauge("AppCount", () => { return _appCount; }, "",
            "The number of enabled apps");

        ConfigGauge = AgileConfigMeter.CreateObservableGauge("ConfigCount", () => { return _configCount; }, "",
            "The number of enabled configuration items");

        ServiceGauge = AgileConfigMeter.CreateObservableGauge("ServiceCount", () => { return _serviceCount; }, "",
            "The number of registered services");

        ClientGauge = AgileConfigMeter.CreateObservableGauge("ClientCount", () => { return _clientCount; }, "",
            "The number of connected clients");

        NodeGauge = AgileConfigMeter.CreateObservableGauge("NodeCount", () => { return _serverNodeCount; }, "",
            "The number of nodes");

        MemoryUsedGauge =
            AgileConfigMeter.CreateObservableGauge("MemoryUsed", () => { return _memoryUsed; }, "MB",
                "Memory used (MB)");

        CpuUsedGauge =
            AgileConfigMeter.CreateObservableGauge("CpuUsed", () => { return _cpuUsed; }, "%", "CPU used percent");

        PullAppConfigCounter = AgileConfigMeter.CreateCounter<long>("PullAppConfigCounter", "",
            "The number of times the app configuration was pulled");

        // The snapshot gauges are read when metrics are collected, so they need no polling loop.
        // A version is an opaque hash and cannot be a measurement value: it is the "version" tag of a constant 1,
        // the usual form of an info metric. Only the current version is reported, one series per node at a time.
        SnapshotInfoGauge = AgileConfigMeter.CreateObservableGauge("SnapshotInfo",
            () => _snapshotStore.Current is { } snapshot
                ? [new Measurement<int>(1, new KeyValuePair<string, object>("version", snapshot.Version))]
                : Array.Empty<Measurement<int>>(), "",
            "Always 1; the version tag is the configuration snapshot this node serves");

        SnapshotGeneratedTimeGauge = AgileConfigMeter.CreateObservableGauge("SnapshotGeneratedTime",
            () => UnixSeconds(_snapshotStore.Current?.GeneratedAt), "s",
            "When the configuration snapshot this node serves was generated (Unix time)");

        SnapshotLastSyncTimeGauge = AgileConfigMeter.CreateObservableGauge("SnapshotLastSyncTime",
            () => UnixSeconds(_syncState?.LastAttemptAt), "s",
            "When this node last finished an attempt to update its snapshot (Unix time): a sync from the management node on a service node, a build from the database on the management node");

        SnapshotLastSyncSuccessGauge = AgileConfigMeter.CreateObservableGauge("SnapshotLastSyncSuccess",
            () => _syncState?.LastSucceeded is { } succeeded
                ? [new Measurement<int>(succeeded ? 1 : 0)]
                : Array.Empty<Measurement<int>>(), "",
            "1 when the last attempt to update the snapshot succeeded, 0 when it failed");

        // On a service node the time saved next to the snapshot also covers syncs before a restart.
        SnapshotLastSuccessfulSyncTimeGauge = AgileConfigMeter.CreateObservableGauge(
            "SnapshotLastSuccessfulSyncTime",
            () => UnixSeconds(_syncStatus?.LastConfirmed ?? _syncState?.LastSuccessAt), "s",
            "When this node last updated or confirmed its snapshot successfully (Unix time)");
    }

    public static Meter AgileConfigMeter { get; }
    public ObservableGauge<long> MemoryUsedGauge { get; }
    public ObservableGauge<double> CpuUsedGauge { get; }

    public ObservableGauge<int> AppGauge { get; }
    public ObservableGauge<int> ConfigGauge { get; }
    public ObservableGauge<int> ServiceGauge { get; }
    public ObservableGauge<int> ClientGauge { get; }
    public ObservableGauge<int> NodeGauge { get; }

    public Counter<long> PullAppConfigCounter { get; }

    public ObservableGauge<int> SnapshotInfoGauge { get; }
    public ObservableGauge<double> SnapshotGeneratedTimeGauge { get; }
    public ObservableGauge<double> SnapshotLastSyncTimeGauge { get; }
    public ObservableGauge<int> SnapshotLastSyncSuccessGauge { get; }
    public ObservableGauge<double> SnapshotLastSuccessfulSyncTimeGauge { get; }

    private static IEnumerable<Measurement<double>> UnixSeconds(DateTimeOffset? time)
    {
        return time is { } value
            ? [new Measurement<double>(value.ToUnixTimeMilliseconds() / 1000d)]
            : Array.Empty<Measurement<double>>();
    }

    public void Start()
    {
        _ = StartCheckAppCountAsync();
    }

    private Task StartCheckAppCountAsync()
    {
        return Task.Factory.StartNew(async () =>
        {
            while (true)
            {
                try
                {
                    if (_appService == null)
                        UpdateFromSnapshot();
                    else
                        await UpdateFromDatabaseAsync();
                }
                catch
                {
                }

                try
                {
                    UpdateResourceUsage();
                }
                catch
                {
                }

                await Task.Delay(1000 * _checkInterval);
            }
        }, TaskCreationOptions.LongRunning);
    }

    private async Task UpdateFromDatabaseAsync()
    {
        _appCount = await _appService.CountEnabledAppsAsync();

        _configCount = await _configService.CountEnabledConfigsAsync();

        var services = await _serviceInfoService.GetAllServiceInfoAsync();
        _serviceCount = services.Count;

        // Service node client counts are the ones they last reported over the node channel.
        var nodes = _nodeDirectory.GetNodes();
        _serverNodeCount = nodes.Count;
        _clientCount = nodes.Sum(x => x.ClientCount);
    }

    /// <summary>
    ///     Service nodes have no database: apps and configuration items come from the snapshot, clients are the
    ///     ones connected to this node, and the registry and node counts are not reported.
    /// </summary>
    private void UpdateFromSnapshot()
    {
        var snapshot = _snapshotStore.Current;
        if (snapshot != null)
        {
            _appCount = snapshot.Apps.Count;
            _configCount = snapshot.Entries.Sum(x => x.Configs.Count);
        }

        _clientCount = _clients.Count;
    }

    private void UpdateResourceUsage()
    {
        if (_resourceMonitor == null) return;

        var window = TimeSpan.FromSeconds(3);
        var utilization = _resourceMonitor.GetUtilization(window);
        _memoryUsed = (long)utilization.MemoryUsedInBytes / 1024 / 1024;
        _cpuUsed = utilization.CpuUsedPercentage;
    }
}

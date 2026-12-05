using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite;
using AgileConfig.Server.Apisite.Metrics;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Data.Repository.Selector;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ApiSiteTests;

[TestClass]
[DoNotParallelize]
public class MeterServiceTests
{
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
    public void SnapshotGauges_ReportTheServedSnapshot_AndTheLastSyncResult()
    {
        var time = new AdjustableTimeProvider();
        var generatedAt = time.GetUtcNow().AddMinutes(-5);
        var store = new NodeSnapshotStore();
        store.Swap(NodeSnapshot.Create(["DEV"], [new NodeSnapshotApp("app", "secret")], [], generatedAt));
        var syncState = new NodeSnapshotSyncState(time);
        using var provider = new ServiceCollection().BuildServiceProvider();
        var meter = new MeterService(provider.GetRequiredService<IServiceScopeFactory>(), store,
            new WebsocketCollection(), syncState);

        var info = Collect(meter.SnapshotInfoGauge).Single();
        Assert.AreEqual(1d, info.Value);
        Assert.AreEqual(store.Current.Version, info.Tags["version"]);
        Assert.AreEqual(generatedAt.ToUnixTimeSeconds(), Collect(meter.SnapshotGeneratedTimeGauge).Single().Value);
        // Nothing is reported before the first attempt.
        Assert.IsEmpty(Collect(meter.SnapshotLastSyncTimeGauge));
        Assert.IsEmpty(Collect(meter.SnapshotLastSyncSuccessGauge));
        Assert.IsEmpty(Collect(meter.SnapshotLastSuccessfulSyncTimeGauge));

        syncState.Succeeded();
        var succeededAt = time.GetUtcNow().ToUnixTimeSeconds();
        Assert.AreEqual(succeededAt, Collect(meter.SnapshotLastSyncTimeGauge).Single().Value);
        Assert.AreEqual(1d, Collect(meter.SnapshotLastSyncSuccessGauge).Single().Value);
        Assert.AreEqual(succeededAt, Collect(meter.SnapshotLastSuccessfulSyncTimeGauge).Single().Value);

        time.Advance(TimeSpan.FromSeconds(30));
        syncState.Failed();
        Assert.AreEqual(time.GetUtcNow().ToUnixTimeSeconds(), Collect(meter.SnapshotLastSyncTimeGauge).Single().Value);
        Assert.AreEqual(0d, Collect(meter.SnapshotLastSyncSuccessGauge).Single().Value);
        Assert.AreEqual(succeededAt, Collect(meter.SnapshotLastSuccessfulSyncTimeGauge).Single().Value);
    }

    [TestMethod]
    public void SnapshotGauges_OnARestartedServiceNode_ReportTheSavedConfirmation()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AgileConfig.MeterServiceTests", Guid.NewGuid().ToString("N"));
        try
        {
            var time = new AdjustableTimeProvider();
            var options = NodeSyncOptions.From(new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string>
                {
                    ["node:upstream"] = "http://management:5000/",
                    ["node:token"] = "token"
                }).Build());
            new NodeSyncStatus(options, directory, time, NullLogger<NodeSyncStatus>.Instance).Confirmed();
            var confirmedAt = time.GetUtcNow().ToUnixTimeSeconds();

            time.Advance(TimeSpan.FromHours(1));
            var status = new NodeSyncStatus(options, directory, time, NullLogger<NodeSyncStatus>.Instance);
            status.Load();
            using var provider = new ServiceCollection().BuildServiceProvider();
            var meter = new MeterService(provider.GetRequiredService<IServiceScopeFactory>(), new NodeSnapshotStore(),
                new WebsocketCollection(), new NodeSnapshotSyncState(time), status);

            Assert.IsEmpty(Collect(meter.SnapshotInfoGauge));
            Assert.IsEmpty(Collect(meter.SnapshotGeneratedTimeGauge));
            Assert.IsEmpty(Collect(meter.SnapshotLastSyncSuccessGauge));
            Assert.AreEqual(confirmedAt, Collect(meter.SnapshotLastSuccessfulSyncTimeGauge).Single().Value);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public async Task ManagementNode_ReportsItsSnapshotBuilds()
    {
        using var host = new V2ApiSiteTestHost();
        var refresher = host.Services.GetRequiredService<NodeSnapshotRefresher>();
        await refresher.RunAsync(true, CancellationToken.None);
        var meter = (MeterService)host.Services.GetRequiredService<IMeterService>();

        var snapshot = host.Services.GetRequiredService<INodeSnapshotStore>().GetRequired();
        Assert.AreEqual(snapshot.Version, Collect(meter.SnapshotInfoGauge).Single().Tags["version"]);
        Assert.AreEqual(1d, Collect(meter.SnapshotLastSyncSuccessGauge).Single().Value);
        var lastSuccess = Collect(meter.SnapshotLastSuccessfulSyncTimeGauge).Single().Value;

        var circuit = host.Services.GetRequiredService<DatabaseCircuitRegistry>().Get();
        for (var i = 0; i < 3; i++)
            Assert.Throws<DatabaseUnavailableException>(() => circuit.Execute<int>(() => throw new TimeoutException()));
        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => refresher.RunAsync(true, CancellationToken.None));

        Assert.AreEqual(0d, Collect(meter.SnapshotLastSyncSuccessGauge).Single().Value);
        Assert.AreEqual(lastSuccess, Collect(meter.SnapshotLastSuccessfulSyncTimeGauge).Single().Value);
        // The snapshot in use is still reported.
        Assert.AreEqual(snapshot.Version, Collect(meter.SnapshotInfoGauge).Single().Tags["version"]);
    }

    private static List<(double Value, Dictionary<string, object> Tags)> Collect(Instrument instrument)
    {
        var measurements = new List<(double, Dictionary<string, object>)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (published, l) =>
        {
            if (ReferenceEquals(published, instrument)) l.EnableMeasurementEvents(published);
        };
        listener.SetMeasurementEventCallback<int>((_, value, tags, _) =>
            measurements.Add((value, tags.ToArray().ToDictionary(x => x.Key, x => x.Value))));
        listener.SetMeasurementEventCallback<double>((_, value, tags, _) =>
            measurements.Add((value, tags.ToArray().ToDictionary(x => x.Key, x => x.Value))));
        listener.Start();
        listener.RecordObservableInstruments();
        return measurements;
    }
}

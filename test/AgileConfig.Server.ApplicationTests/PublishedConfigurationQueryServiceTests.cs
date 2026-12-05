using System;
using System.Linq;
using System.Threading.Tasks;
using AgileConfig.Server.Application;
using AgileConfig.Server.Application.Configurations;
using AgileConfig.Server.Snapshot;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AgileConfig.Server.ApplicationTests;

[TestClass]
public sealed class PublishedConfigurationQueryServiceTests
{
    [TestMethod]
    public async Task GetAsync_ReturnsTimelineAndPublishedConfigurationsFromTheSnapshot()
    {
        var service = new PublishedConfigurationQueryService(Store(new NodeSnapshotEntry("app-1", "PROD",
            "timeline-1", [new NodeSnapshotConfig("config-1", "group", "key", "value")])));

        var result = await service.GetAsync("app-1", "PROD");

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("timeline-1", result.Value.PublishTimelineId);
        var configuration = result.Value.Configurations.Single();
        Assert.AreEqual("config-1", configuration.Id);
        Assert.AreEqual("group", configuration.Group);
        Assert.AreEqual("key", configuration.Key);
        Assert.AreEqual("value", configuration.Value);
    }

    [TestMethod]
    public async Task GetAsync_WhenApplicationIsNotInTheSnapshot_ReturnsNotFound()
    {
        // Disabled and deleted applications are left out of the snapshot.
        var service = new PublishedConfigurationQueryService(Store());

        var result = await service.GetAsync("app-2", "PROD");

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(ApplicationError.NotFound, result.Error);
    }

    [TestMethod]
    public async Task GetAsync_WhenAConfiguredEnvironmentHasNoData_ReportsUnavailableInsteadOfAnEmptyList()
    {
        var service = new PublishedConfigurationQueryService(Store());

        await Assert.ThrowsAsync<NodeSnapshotUnavailableException>(() => service.GetAsync("app-1", "PROD"));
    }

    private static NodeSnapshotStore Store(params NodeSnapshotEntry[] entries)
    {
        var store = new NodeSnapshotStore();
        store.Swap(NodeSnapshot.Create(["DEV", "PROD"], [new NodeSnapshotApp("app-1", "secret")], entries,
            DateTimeOffset.UnixEpoch));
        return store;
    }
}

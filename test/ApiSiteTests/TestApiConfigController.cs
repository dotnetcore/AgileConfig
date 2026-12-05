using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Controllers.api.Models;
using AgileConfig.Server.Apisite.Metrics;
using AgileConfig.Server.Apisite.Models;
using AgileConfig.Server.Application.Configurations;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace ApiSiteTests;

[TestClass]
public class TestApiConfigController
{
    [TestMethod]
    public async Task GetAppConfig_WithValidApp_ReturnsConfigsFromTheSnapshot()
    {
        var store = new NodeSnapshotStore();
        store.Swap(NodeSnapshot.Create(["DEV"], [new NodeSnapshotApp("001", "1")],
        [
            new NodeSnapshotEntry("001", "DEV", "timeline-1",
            [
                new NodeSnapshotConfig("001", "", "key1", "val1"),
                new NodeSnapshotConfig("002", "group1", "key2", "val2")
            ])
        ], DateTimeOffset.UnixEpoch));
        var ctrl = CreateController(store);

        var act = await ctrl.GetAppConfig("001", new EnvString { Value = "DEV" });

        Assert.IsNotNull(act.Value);
        Assert.IsInstanceOfType(act.Value, typeof(List<ApiConfigVM>));
        Assert.HasCount(2, act.Value);
        Assert.AreEqual("timeline-1", ctrl.Response.Headers["publish-time-line-id"].ToString());
    }

    [TestMethod]
    public async Task GetAppConfig_WithDisabledApp_ReturnsNotFound()
    {
        // Disabled applications are not part of the snapshot.
        var store = new NodeSnapshotStore();
        store.Swap(NodeSnapshot.Create(["DEV"], [], [], DateTimeOffset.UnixEpoch));
        var ctrl = CreateController(store);

        var act = await ctrl.GetAppConfig("001", new EnvString { Value = "DEV" });

        Assert.IsNull(act.Value);
        Assert.IsInstanceOfType(act.Result, typeof(NotFoundResult));
    }

    [TestMethod]
    public async Task GetAppConfig_WhenAConfiguredEnvironmentHasNoData_ReportsUnavailableInsteadOfAnEmptyList()
    {
        var store = new NodeSnapshotStore();
        store.Swap(NodeSnapshot.Create(["DEV", "TEST"], [new NodeSnapshotApp("001", "1")],
            [new NodeSnapshotEntry("001", "DEV", "timeline-1", [])], DateTimeOffset.UnixEpoch));
        var ctrl = CreateController(store);

        await Assert.ThrowsAsync<NodeSnapshotUnavailableException>(() =>
            ctrl.GetAppConfig("001", new EnvString { Value = "TEST" }));
    }

    private static AgileConfig.Server.Apisite.Controllers.api.ConfigController CreateController(
        INodeSnapshotStore store)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["Authorization"] = "Basic MDAxOjE=";

        return new AgileConfig.Server.Apisite.Controllers.api.ConfigController(
            new Mock<IConfigService>().Object,
            new Mock<IAppService>().Object,
            store,
            new Mock<IMeterService>().Object,
            new Mock<IConfigurationManagementService>().Object
        )
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }
}

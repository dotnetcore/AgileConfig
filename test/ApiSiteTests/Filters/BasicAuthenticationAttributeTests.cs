using System;
using System.Threading.Tasks;
using AgileConfig.Server.Service;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AgileConfig.Server.Apisite.Filters.Tests;

[TestClass]
public class BasicAuthenticationAttributeTests
{
    [TestMethod]
    public async Task ValidTest()
    {
        // Only enabled applications are part of the snapshot: "01", "02" and "03" are missing or disabled.
        var store = new NodeSnapshotStore();
        store.Swap(NodeSnapshot.Create(["DEV"],
        [
            new NodeSnapshotApp("app01", "11"),
            new NodeSnapshotApp("app02", null),
            new NodeSnapshotApp("app03", "")
        ], [], DateTimeOffset.UnixEpoch));
        var http = new DefaultHttpContext();
        var filter = new AppBasicAuthenticationAttribute(new AppBasicAuthService(store));
        var result = await filter.Valid(http.Request);
        Assert.IsFalse(result);
        http.Request.Headers["Authorization"] = "Basic MDM6MQ==";
        result = await filter.Valid(http.Request);
        Assert.IsFalse(result);
        http.Request.Headers["Authorization"] = "Basic YXBwMDE6MTEx=";
        result = await filter.Valid(http.Request);
        Assert.IsFalse(result);
        http.Request.Headers["Authorization"] = "Basic YXBwMDE6MTE=";
        result = await filter.Valid(http.Request);
        Assert.IsTrue(result);

        http.Request.Headers["Authorization"] = "Basic YXBwMDI6";
        result = await filter.Valid(http.Request);
        Assert.IsTrue(result);
        http.Request.Headers["Authorization"] = "Basic YXBwMDM6";
        result = await filter.Valid(http.Request);
        Assert.IsTrue(result);
    }
}
using System;
using System.Collections.Generic;
using AgileConfig.Server.Apisite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ApiSiteTests;

[TestClass]
public class ListenerPortsTests
{
    [TestMethod]
    [DataRow(null, null, false, 5000, 5000)]
    [DataRow("", " ", false, 5000, 5000)]
    [DataRow("5100", null, true, 5100, 5000)]
    [DataRow(null, "5200", true, 5000, 5200)]
    [DataRow("5100", "5100", true, 5100, 5100)]
    [DataRow(" 5100 ", "5200", true, 5100, 5200)]
    public void OptionalPorts_DefaultIndependently(string admin, string client, bool enabled,
        int expectedAdmin, int expectedClient)
    {
        var options = ListenerPorts.From(Settings(admin, client));
        Assert.AreEqual(enabled, options.Enabled);
        Assert.AreEqual(expectedAdmin, options.AdminPort);
        Assert.AreEqual(expectedClient, options.ClientPort);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("65536")]
    [DataRow("http://*:5000")]
    [DataRow("abc")]
    [DataRow("5000.0")]
    public void InvalidPorts_FailExplicitly(string value)
    {
        StringAssert.Contains(Assert.Throws<ArgumentException>(
            () => ListenerPorts.From(Settings(value, null))).Message, "admin_port");
        StringAssert.Contains(Assert.Throws<ArgumentException>(
            () => ListenerPorts.From(Settings(null, value))).Message, "client_port");
    }

    [TestMethod]
    [DataRow("Kestrel:Endpoints:Other:Url", "http://127.0.0.1:5002")]
    [DataRow("preferHostingUrls", "true")]
    public void ConflictingHostingConfiguration_IsRejectedOnlyWithExplicitPorts(string key, string value)
    {
        var configuration = Settings(null, null);
        configuration[key] = value;
        Assert.IsFalse(ListenerPorts.From(configuration).Enabled);
        configuration["client_port"] = "5100";
        Assert.Throws<ArgumentException>(() => ListenerPorts.From(configuration));
    }

    [TestMethod]
    public void ServiceNode_NeverServesAdmin_EvenOnASharedPort()
    {
        var configuration = Settings("5100", "5100");
        configuration["node:upstream"] = "http://localhost:5000/";
        var options = ListenerPorts.From(configuration);
        Assert.IsFalse(options.ServesAdmin(5100));
        Assert.IsTrue(options.ServesClients(5100));
        Assert.IsFalse(options.ServesClients(5200));
    }

    private static IConfigurationRoot Settings(string admin, string client) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
        {
            ["admin_port"] = admin,
            ["client_port"] = client,
            ["urls"] = "http://127.0.0.1:6000"
        }).Build();
}

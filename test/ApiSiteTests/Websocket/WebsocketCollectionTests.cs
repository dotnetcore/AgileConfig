using System;
using System.Net.WebSockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AgileConfig.Server.Apisite.Websocket.Tests;

[TestClass]
public class WebsocketCollectionTests
{
    [TestMethod]
    public void AddClientTest()
    {
        var collection = new WebsocketCollection();

        var client = new WebsocketClient();
        client.Id = Guid.NewGuid().ToString();
        collection.AddClient(client);
        collection.AddClient(client);
        Assert.AreEqual(1, collection.Count);

        var client1 = new WebsocketClient();
        client1.Id = Guid.NewGuid().ToString();
        collection.AddClient(client1);
        collection.AddClient(client1);
        Assert.AreEqual(2, collection.Count);
    }

    [TestMethod]
    public void RemoveClientTest()
    {
        var collection = new WebsocketCollection();

        var client = new WebsocketClient();
        client.Id = Guid.NewGuid().ToString();
        collection.AddClient(client);
        var client1 = new WebsocketClient();
        client1.Id = Guid.NewGuid().ToString();
        collection.AddClient(client1);
        Assert.AreEqual(2, collection.Count);

        collection.RemoveClient(client1, WebSocketCloseStatus.Empty, "");
        collection.RemoveClient(client1, WebSocketCloseStatus.Empty, "");
        Assert.AreEqual(1, collection.Count);
        collection.RemoveClient(client, WebSocketCloseStatus.Empty, "");
        collection.RemoveClient(client, WebSocketCloseStatus.Empty, "");
        Assert.AreEqual(0, collection.Count);
    }
}
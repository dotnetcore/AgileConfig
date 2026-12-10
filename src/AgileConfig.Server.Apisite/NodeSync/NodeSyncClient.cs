using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.Controllers.api.Models;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Keeps a service node's snapshot in step with the management node. Loads the saved snapshot at startup, checks
///     the management node every <c>node:syncIntervalSeconds</c> and also syncs as soon as the node channel reports a
///     new version. A failed sync keeps the snapshot already served.
///     The copy of the service list (<see cref="ServiceRegistryReplica" />) is refreshed the same way: periodically,
///     when the node channel connects and when the management node announces a change. It is kept in memory only.
/// </summary>
public sealed class NodeSyncClient(
    NodeSyncOptions options,
    NodeIdentity identity,
    INodeSyncTransport transport,
    INodeSnapshotStore store,
    NodeSnapshotFileStore files,
    NodeSyncStatus status,
    NodeSnapshotSyncState syncState,
    ServiceRegistryReplica registry,
    IWebsocketCollection clients,
    TimeProvider timeProvider,
    ILogger<NodeSyncClient> logger) : BackgroundService
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim _registryGate = new(1, 1);
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private WebSocket _channel;
    private int _registryFailures;
    private int _registryQueued;

    public string NodeId => identity.NodeId;

    /// <summary>
    ///     Id of this process, sent with every report so the management node can tell a reconnect of this node from
    ///     another node using the same node id.
    /// </summary>
    public string InstanceId { get; } = Guid.NewGuid().ToString("N");

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        NodeSnapshotFiles.LoadFromDisk(store, files, logger);
        status.Load();
        logger.LogInformation("Service node {NodeId} ({NodeIdSource}) syncs its configuration snapshot from {Upstream}.",
            NodeId, options.NodeId == null ? "generated" : "node:id", options.Upstream);
        return base.StartAsync(cancellationToken);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return Task.WhenAll(PollAsync(stoppingToken), ChannelAsync(stoppingToken));
    }

    /// <summary>
    ///     Downloads the management node's snapshot unless this node already has it. Throws when the management node
    ///     cannot be reached or returns something unusable; the snapshot already served is kept.
    /// </summary>
    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        await _syncGate.WaitAsync(cancellationToken);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, options.SnapshotUri);
            request.Headers.Add(NodeSyncOptions.TokenHeader, options.Token);
            var current = store.Current;
            if (current != null)
                request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue($"\"{current.Version}\""));

            using var response = await transport.SendAsync(request, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                Confirmed();
                return;
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new InvalidOperationException(
                    "The management node rejected the node token (HTTP 401); check node:token on both nodes.");
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new InvalidOperationException(
                    "The management node has no node sync endpoints (HTTP 404); set node:token on the management node.");
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"The management node returned HTTP {(int)response.StatusCode} for the snapshot.", null,
                    response.StatusCode);

            var snapshot = NodeSnapshotSerializer.Deserialize(
                await response.Content.ReadAsByteArrayAsync(timeout.Token));
            if (snapshot.Version == store.Current?.Version)
            {
                Confirmed();
                return;
            }

            // Saved first: a node that cannot keep the snapshot on disk would lose it on restart.
            files.Save(snapshot);
            var changed = store.Swap(snapshot);
            Confirmed();
            NodeSnapshotFiles.ReloadClients(clients, changed);
            logger.LogInformation("Synced configuration snapshot {Version} generated at {GeneratedAt}.",
                snapshot.Version, snapshot.GeneratedAt);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            syncState.Failed();
            throw;
        }
        finally
        {
            _syncGate.Release();
        }

        await ReportAsync(cancellationToken);
    }

    private void Confirmed()
    {
        status.Confirmed();
        syncState.Succeeded();
    }

    private async Task PollAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = options.SyncInterval;
            try
            {
                await SyncAsync(stoppingToken);
                if (failures > 0) logger.LogInformation("The management node can be reached again.");
                failures = 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                var retry = DatabaseMaintenanceService.RetryDelay(++failures);
                if (retry < delay) delay = retry;
                LogSyncFailure(exception, failures, delay);
            }

            await ReportAsync(stoppingToken);
            await RefreshRegistryAsync(stoppingToken);
            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ChannelAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        var refusals = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            WebSocket socket = null;
            using var connected = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            try
            {
                socket = await transport.ConnectAsync(options.ChannelUri, options.Token, stoppingToken);
                Volatile.Write(ref _channel, socket);
                failures = 0;
                logger.LogInformation("Connected to the node channel of {Upstream}.", options.Upstream);
                await ReportAsync(stoppingToken);
                _ = HeartbeatAsync(connected.Token);
                // Changes announced while the channel was down were missed.
                _ = RefreshRegistryAsync(stoppingToken);

                var refused = false;
                while (true)
                {
                    var message = await NodeSyncChannel.ReceiveAsync(socket, stoppingToken);
                    if (message == null) break;
                    if (message.Type == NodeSyncMessage.SnapshotType && message.Version != store.Current?.Version)
                        _ = SyncQuietlyAsync(stoppingToken);
                    else if (message.Type == NodeSyncMessage.RegistryType)
                        _ = RefreshRegistryAsync(stoppingToken);
                    else if (message.Type == NodeSyncMessage.RequestType)
                        _ = RespondAsync(socket, message, stoppingToken);
                    else if (message.Type == NodeSyncMessage.RefusedType)
                    {
                        refused = true;
                        logger.LogError(
                            "The management node refused service node {NodeId} on the node channel: {Reason} The node keeps syncing its snapshot but is not listed on the management node; retrying.",
                            NodeId, message.Error);
                    }
                }

                if (refused) refusals++;
                else
                {
                    refusals = 0;
                    logger.LogInformation("The management node closed the node channel; reconnecting.");
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                failures++;
                if (failures == 1)
                    logger.LogWarning(exception, "The node channel to {Upstream} failed; reconnecting.",
                        options.Upstream);
            }
            finally
            {
                await connected.CancelAsync();
                Interlocked.CompareExchange(ref _channel, null, socket);
                if (socket != null)
                {
                    await NodeSyncChannel.CloseQuietlyAsync(socket);
                    socket.Dispose();
                }
            }

            try
            {
                await Task.Delay(DatabaseMaintenanceService.RetryDelay(Math.Max(1, failures + refusals)),
                    timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    ///     Refreshes the copy of the service list from the management node and, when it changed, tells the clients of
    ///     this node to reload their service list. Calls made while a refresh is waiting to start are merged into it.
    ///     A failure keeps the copy already served and is logged; returns whether the copy is current.
    /// </summary>
    public async Task<bool> RefreshRegistryAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _registryQueued, 1) == 1) return true;
        try
        {
            await _registryGate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Volatile.Write(ref _registryQueued, 0);
            return false;
        }

        try
        {
            // From here on a new announcement may describe a change this refresh does not see: queue another.
            Volatile.Write(ref _registryQueued, 0);
            await RefreshRegistryCoreAsync(cancellationToken);
            if (Interlocked.Exchange(ref _registryFailures, 0) > 0)
                logger.LogInformation("The service list copy is in step with the management node again.");
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception)
        {
            var failures = Interlocked.Increment(ref _registryFailures);
            var current = registry.Current;
            if (failures == 1)
                logger.LogWarning(exception,
                    "The service list could not be refreshed from {Upstream}; {Serving}.", options.Upstream,
                    current == null
                        ? "service list reads are forwarded to the management node"
                        : $"serving the copy of version {current.Version}");
            else
                logger.LogDebug("The service list could not be refreshed from {Upstream} ({Failures} attempts): {Error}",
                    options.Upstream, failures, exception.Message);
            return false;
        }
        finally
        {
            _registryGate.Release();
        }
    }

    private async Task RefreshRegistryCoreAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, options.RegistryUri);
        request.Headers.Add(NodeSyncOptions.TokenHeader, options.Token);
        var current = registry.Current;
        if (current != null) request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue($"\"{current.Version}\""));

        using var response = await transport.SendAsync(request, timeout.Token);
        if (response.StatusCode == HttpStatusCode.NotModified) return;
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"The management node returned HTTP {(int)response.StatusCode} for the service list.", null,
                response.StatusCode);

        var services = await response.Content.ReadFromJsonAsync<List<ApiServiceInfoVM>>(
            ServiceRegistryList.JsonOptions, timeout.Token);
        var list = ServiceRegistryList.From(services ?? []);
        if (!registry.Swap(list)) return;

        // After the swap, so the clients read the new list from this node.
        clients.SendActionToAll(new WebsocketAction
        {
            Module = ActionModule.RegisterCenter,
            Action = ActionConst.Reload
        });
        logger.LogDebug("Service list copy updated to version {Version} ({Count} services).", list.Version,
            list.Services.Count);
    }

    /// <summary>
    ///     Reports while the node channel is connected, so the management node keeps hearing from this node whatever
    ///     <c>node:syncIntervalSeconds</c> is.
    /// </summary>
    private async Task HeartbeatAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(NodeSyncOptions.HeartbeatInterval, timeProvider, cancellationToken);
                await ReportAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task SyncQuietlyAsync(CancellationToken stoppingToken)
    {
        try
        {
            await SyncAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "The snapshot announced by the management node could not be synced; the periodic check will retry.");
        }
    }

    /// <summary>
    ///     Answers a request from the management node about this node's clients.
    /// </summary>
    private async Task RespondAsync(WebSocket socket, NodeSyncMessage request, CancellationToken stoppingToken)
    {
        try
        {
            var response = await NodeClientRequests.HandleAsync(clients, request);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await NodeSyncChannel.SendAsync(socket, _sendLock, response, timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "The response to node request {RequestId} could not be sent.",
                request.RequestId);
        }
    }

    /// <summary>
    ///     Tells the management node which snapshot this node serves and how many clients it has. Best effort.
    /// </summary>
    private async Task ReportAsync(CancellationToken cancellationToken)
    {
        var socket = Volatile.Read(ref _channel);
        if (socket is not { State: WebSocketState.Open }) return;

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await NodeSyncChannel.SendAsync(socket, _sendLock, new NodeSyncMessage
            {
                Type = NodeSyncMessage.ReportType,
                NodeId = NodeId,
                InstanceId = InstanceId,
                Version = store.Current?.Version,
                ClientCount = clients.Count
            }, timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "The node report could not be sent.");
        }
    }

    private void LogSyncFailure(Exception exception, int failures, TimeSpan retry)
    {
        var version = store.Current?.Version;
        if (failures == 1)
            logger.LogWarning(exception,
                "The configuration snapshot could not be synced from {Upstream}; serving snapshot {Version}, retrying in {Seconds} seconds.",
                options.Upstream, version ?? "(none)", retry.TotalSeconds);
        else
            logger.LogWarning(
                "The configuration snapshot could not be synced from {Upstream} ({Failures} attempts, last error: {Error}); serving snapshot {Version}, retrying in {Seconds} seconds.",
                options.Upstream, failures, exception.Message, version ?? "(none)", retry.TotalSeconds);
    }
}

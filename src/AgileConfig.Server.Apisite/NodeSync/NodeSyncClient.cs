using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     Keeps a service node's snapshot in step with the management node. Loads the saved snapshot at startup, checks
///     the management node every <c>node:syncIntervalSeconds</c> and also syncs as soon as the node channel reports a
///     new version. A failed sync keeps the snapshot already served.
/// </summary>
public sealed class NodeSyncClient(
    NodeSyncOptions options,
    NodeIdentity identity,
    INodeSyncTransport transport,
    INodeSnapshotStore store,
    NodeSnapshotFileStore files,
    NodeSyncStatus status,
    NodeSnapshotSyncState syncState,
    IWebsocketCollection clients,
    TimeProvider timeProvider,
    ILogger<NodeSyncClient> logger) : BackgroundService
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private WebSocket _channel;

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

                var refused = false;
                while (true)
                {
                    var message = await NodeSyncChannel.ReceiveAsync(socket, stoppingToken);
                    if (message == null) break;
                    if (message.Type == NodeSyncMessage.SnapshotType && message.Version != store.Current?.Version)
                        _ = SyncQuietlyAsync(stoppingToken);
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

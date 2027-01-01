using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Service;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite;

/// <summary>
///     Rebuilds the node's snapshot from the database, saves it to disk and tells affected clients to reload.
/// </summary>
public sealed class NodeSnapshotRefresher(
    IServiceScopeFactory scopeFactory,
    INodeSnapshotStore store,
    NodeSnapshotFileStore files,
    IWebsocketCollection clients,
    ILogger<NodeSnapshotRefresher> logger,
    NodeSyncHub hub = null,
    NodeSnapshotSyncState syncState = null) : INodeSnapshotRefresher
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<NodeSnapshotEntryKey> _pending = [];
    private readonly NodeSnapshotBuildState _state = new();

    public async Task RefreshAsync(string appId = null, string env = null,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(appId) && !string.IsNullOrEmpty(env))
            lock (_pending)
            {
                _pending.Add(new NodeSnapshotEntryKey(appId, env.ToUpperInvariant()));
            }

        try
        {
            await RunAsync(false, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception,
                "The configuration snapshot could not be refreshed after a change; the periodic check will retry.");
        }
    }

    /// <summary>
    ///     Builds and applies a snapshot. Throws when the database cannot be read.
    /// </summary>
    /// <param name="verify">Also look for releases this node was not told about.</param>
    /// <param name="cancellationToken">Token used to stop waiting for the build.</param>
    public async Task RunAsync(bool verify, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            NodeSnapshotEntryKey[] changed;
            lock (_pending)
            {
                changed = [.. _pending];
            }

            using var scope = scopeFactory.CreateScope();
            var snapshot = await scope.ServiceProvider.GetRequiredService<INodeSnapshotBuilder>()
                .BuildAsync(_state, store.Current, changed, verify, cancellationToken);

            lock (_pending)
            {
                _pending.ExceptWith(changed);
            }

            Apply(snapshot);
            syncState?.Succeeded();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            syncState?.Failed();
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Apply(NodeSnapshot snapshot)
    {
        var previous = store.Current?.Version;
        if (previous == snapshot.Version) return;

        try
        {
            files.Save(snapshot);
        }
        catch (Exception exception)
        {
            // The database is the source of truth here, so serving the new content matters more than the disk copy.
            logger.LogError(exception,
                "The configuration snapshot could not be saved to {Directory}; it is only held in memory.",
                files.Directory);
        }

        NodeSnapshotFiles.ReloadClients(clients, store.Swap(snapshot));
        logger.LogInformation(
            "Switched to configuration snapshot {Version} generated at {GeneratedAt} (previous {PreviousVersion}).",
            snapshot.Version, snapshot.GeneratedAt, previous ?? "(none)");
        if (hub != null) _ = hub.NotifyAsync(snapshot.Version);
    }
}

/// <summary>
///     Loads the snapshot saved on disk at startup, then keeps it in step with the database.
/// </summary>
public sealed class NodeSnapshotService(
    NodeSnapshotRefresher refresher,
    INodeSnapshotStore store,
    NodeSnapshotFileStore files,
    InitializationState initialization,
    TimeProvider timeProvider,
    IConfiguration configuration,
    ILogger<NodeSnapshotService> logger) : BackgroundService
{
    private TimeSpan Interval
    {
        get
        {
            var seconds = configuration.GetValue("node:syncIntervalSeconds", 30);
            if (seconds <= 0) throw new ArgumentException("node:syncIntervalSeconds must be greater than 0.");
            return TimeSpan.FromSeconds(seconds);
        }
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // Done while the host starts, so a saved snapshot is in place before the first request.
        NodeSnapshotFiles.LoadFromDisk(store, files, logger);
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await initialization.Ready.WaitAsync(stoppingToken);
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = Interval;
            try
            {
                await refresher.RunAsync(true, stoppingToken);
                if (failures > 0) logger.LogInformation("The configuration snapshot is up to date again.");
                failures = 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                delay = DatabaseMaintenanceService.RetryDelay(++failures);
                logger.LogError(exception,
                    "The configuration snapshot could not be refreshed; retrying in {Seconds} seconds.",
                    delay.TotalSeconds);
            }

            await Task.Delay(delay, timeProvider, stoppingToken);
        }
    }
}

internal static class NodeSnapshotFiles
{
    private static readonly WebsocketAction Reload =
        new() { Action = ActionConst.Reload, Module = ActionModule.ConfigCenter };

    /// <summary>
    ///     Serves the snapshot saved on disk, if there is a usable one.
    /// </summary>
    public static void LoadFromDisk(INodeSnapshotStore store, NodeSnapshotFileStore files, ILogger logger)
    {
        try
        {
            var snapshot = files.Load((file, exception) =>
                logger.LogWarning(exception, "Snapshot file {File} in {Directory} cannot be used.", file,
                    files.Directory));
            if (snapshot == null) return;

            store.Swap(snapshot);
            logger.LogInformation("Loaded configuration snapshot {Version} generated at {GeneratedAt} from disk.",
                snapshot.Version, snapshot.GeneratedAt);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The snapshot directory {Directory} could not be read.", files.Directory);
        }
    }

    /// <summary>
    ///     Tells the clients of the changed application environments to fetch their configuration again.
    /// </summary>
    public static void ReloadClients(IWebsocketCollection clients, IEnumerable<NodeSnapshotEntryKey> changed)
    {
        foreach (var entry in changed) clients.SendActionToAppClients(entry.AppId, entry.Env, Reload);
    }
}

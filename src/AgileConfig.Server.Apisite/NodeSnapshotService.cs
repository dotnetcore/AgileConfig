using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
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
    ILogger<NodeSnapshotRefresher> logger) : INodeSnapshotRefresher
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
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Apply(NodeSnapshot snapshot)
    {
        if (store.Current?.Version == snapshot.Version) return;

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

        var reload = new WebsocketAction { Action = ActionConst.Reload, Module = ActionModule.ConfigCenter };
        foreach (var entry in store.Swap(snapshot))
            WebsocketCollection.Instance.SendActionToAppClients(entry.AppId, entry.Env, reload);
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
        LoadFromDisk();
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

    private void LoadFromDisk()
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
}

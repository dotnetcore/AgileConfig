#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Service;

/// <summary>
///     Published configuration already read from the database, kept between builds so that only changes are read again.
/// </summary>
public sealed class NodeSnapshotBuildState
{
    internal Dictionary<NodeSnapshotEntryKey, PublishedSet> Published { get; } = new();
    internal Dictionary<string, (long Count, string? NewestId)> Fingerprints { get; } = new();

    internal sealed record PublishedSet(string? TimelineId, IReadOnlyList<NodeSnapshotConfig> Configs);
}

public interface INodeSnapshotBuilder
{
    /// <summary>
    ///     Builds a snapshot from the database.
    /// </summary>
    /// <param name="state">Data kept from earlier builds.</param>
    /// <param name="previous">Snapshot in use; its content is kept for environments that cannot be read.</param>
    /// <param name="changed">Applications and environments known to have a new release.</param>
    /// <param name="verify">Also look for releases that were not announced through <paramref name="changed" />.</param>
    Task<NodeSnapshot> BuildAsync(NodeSnapshotBuildState state, NodeSnapshot? previous,
        IReadOnlyCollection<NodeSnapshotEntryKey> changed, bool verify, CancellationToken cancellationToken);
}

public sealed class NodeSnapshotBuilder(
    ISettingService settingService,
    IAppRepository appRepository,
    IAppInheritancedRepository appInheritancedRepository,
    Func<string, IConfigPublishedRepository> configPublishedRepositoryAccessor,
    Func<string, IPublishTimelineRepository> publishTimelineRepositoryAccessor,
    TimeProvider timeProvider,
    ILogger<NodeSnapshotBuilder> logger) : INodeSnapshotBuilder
{
    // Above this many applications one query for the whole environment is cheaper than one query per application.
    private const int BulkReadThreshold = 8;

    public async Task<NodeSnapshot> BuildAsync(NodeSnapshotBuildState state, NodeSnapshot? previous,
        IReadOnlyCollection<NodeSnapshotEntryKey> changed, bool verify, CancellationToken cancellationToken)
    {
        var environments = await settingService.GetEnvironmentList();
        if (environments.Length == 0) throw new InvalidOperationException("No environment is configured.");

        var enabledApps = (await appRepository.AllAsync())
            .Where(x => x.Enabled && !string.IsNullOrEmpty(x.Id))
            .ToDictionary(x => x.Id, StringComparer.Ordinal);
        var inheritances = await appInheritancedRepository.AllAsync();

        foreach (var key in state.Published.Keys.Where(x => !enabledApps.ContainsKey(x.AppId)).ToList())
            state.Published.Remove(key);

        var unreadable = new HashSet<string>(StringComparer.Ordinal);
        foreach (var env in environments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await ReadEnvironmentAsync(state, env, enabledApps.Keys, changed, verify);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                unreadable.Add(env);
                state.Fingerprints.Remove(env);
                logger.LogWarning(exception,
                    "Published configuration of environment {Env} could not be read; its previous content is kept.",
                    env);
            }
        }

        var inheritedApps = inheritances
            .Where(x => x.AppId != null)
            .GroupBy(x => x.AppId, StringComparer.Ordinal)
            .ToDictionary(x => x.Key,
                x => x.OrderBy(i => i.Sort).Select(i => i.InheritancedAppId)
                    .Where(id => id != null && enabledApps.ContainsKey(id)).ToArray(),
                StringComparer.Ordinal);

        var entries = new List<NodeSnapshotEntry>();
        foreach (var appId in enabledApps.Keys)
        {
            // Inherited applications first, in their configured order; the application itself overrides them.
            var chain = inheritedApps.GetValueOrDefault(appId, []).Append(appId).ToArray();
            foreach (var env in environments)
            {
                var sets = chain.Select(x => state.Published.GetValueOrDefault(new NodeSnapshotEntryKey(x, env)))
                    .ToArray();
                if (sets.Any(x => x == null))
                {
                    // Without an entry the node answers "unavailable" instead of serving an empty configuration.
                    var kept = unreadable.Contains(env) ? previous?.GetEntry(appId, env) : null;
                    if (kept != null) entries.Add(kept);
                    continue;
                }

                var merged = new Dictionary<string, NodeSnapshotConfig>(StringComparer.Ordinal);
                foreach (var set in sets)
                foreach (var config in set!.Configs)
                    merged[config.FullKey] = config;

                entries.Add(new NodeSnapshotEntry(appId, env, string.Join('|', sets.Select(x => x!.TimelineId)),
                    merged.Values));
            }
        }

        return NodeSnapshot.Create(environments,
            enabledApps.Values.Select(x => new NodeSnapshotApp(x.Id, x.Secret)),
            entries,
            timeProvider.GetUtcNow());
    }

    private async Task ReadEnvironmentAsync(NodeSnapshotBuildState state, string env,
        IReadOnlyCollection<string> appIds, IReadOnlyCollection<NodeSnapshotEntryKey> changed, bool verify)
    {
        using var timelineRepository = publishTimelineRepositoryAccessor(env);
        using var publishedRepository = configPublishedRepositoryAccessor(env);

        var firstRead = !appIds.Any(x => state.Published.ContainsKey(new NodeSnapshotEntryKey(x, env)));
        var checkAll = false;
        var readFingerprint = verify || firstRead;
        (long Count, string? NewestId) fingerprint = default;
        if (readFingerprint)
        {
            // Every release adds a row and every rollback removes rows, so these two values change with either.
            var count = await timelineRepository.CountAsync(x => x.Env == env);
            var newest = (await timelineRepository.QueryPageAsync(x => x.Env == env, 1, 1,
                nameof(PublishTimeline.PublishTime), "DESC")).FirstOrDefault()?.Id;
            fingerprint = (count, newest);
            checkAll = !state.Fingerprints.TryGetValue(env, out var last) || last != fingerprint;
        }

        // Latest release per application, read in one query when nothing is known about the environment yet.
        Dictionary<string, string?>? latestReleases = null;
        if (checkAll && firstRead)
            latestReleases = (await timelineRepository.QueryAsync(x => x.Env == env))
                .Where(x => x.AppId != null)
                .GroupBy(x => x.AppId, StringComparer.Ordinal)
                .ToDictionary(x => x.Key, x => (string?)x.OrderByDescending(t => t.Version).First().Id,
                    StringComparer.Ordinal);

        var appsToCheck = checkAll
            ? appIds
            : appIds.Where(x =>
            {
                var key = new NodeSnapshotEntryKey(x, env);
                return changed.Contains(key) || !state.Published.ContainsKey(key);
            }).ToList();

        var stale = new List<(NodeSnapshotEntryKey Key, string? TimelineId)>();
        foreach (var appId in appsToCheck)
        {
            var key = new NodeSnapshotEntryKey(appId, env);
            var timelineId = latestReleases != null
                ? latestReleases.GetValueOrDefault(appId)
                : await timelineRepository.GetLastPublishTimelineNodeIdAsync(appId, env);
            if (!state.Published.TryGetValue(key, out var set) || set.TimelineId != timelineId)
                stale.Add((key, timelineId));
        }

        if (stale.Count > BulkReadThreshold)
        {
            var rows = (await publishedRepository.QueryAsync(x => x.Status == ConfigStatus.Enabled && x.Env == env))
                .ToLookup(x => x.AppId, StringComparer.Ordinal);
            foreach (var (key, timelineId) in stale)
                state.Published[key] = new NodeSnapshotBuildState.PublishedSet(timelineId, Convert(rows[key.AppId]));
        }
        else
        {
            foreach (var (key, timelineId) in stale)
            {
                var appId = key.AppId;
                var rows = await publishedRepository.QueryAsync(x =>
                    x.AppId == appId && x.Status == ConfigStatus.Enabled && x.Env == env);
                state.Published[key] = new NodeSnapshotBuildState.PublishedSet(timelineId, Convert(rows));
            }
        }

        if (readFingerprint) state.Fingerprints[env] = fingerprint;
    }

    private static NodeSnapshotConfig[] Convert(IEnumerable<ConfigPublished> rows)
    {
        return rows.Select(x => new NodeSnapshotConfig(x.ConfigId, x.Group, x.Key, x.Value)).ToArray();
    }
}

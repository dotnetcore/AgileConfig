using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.Snapshot;

namespace AgileConfig.Server.Application.Configurations;

public interface IPublishedConfigurationQueryService
{
    Task<ApplicationResult<PublishedConfigurationSnapshot>> GetAsync(
        string applicationId,
        string environment);
}

public sealed record PublishedConfigurationSnapshot(
    string PublishTimelineId,
    IReadOnlyList<Config> Configurations);

public sealed class PublishedConfigurationQueryService : IPublishedConfigurationQueryService
{
    private readonly INodeSnapshotStore _snapshotStore;

    public PublishedConfigurationQueryService(INodeSnapshotStore snapshotStore)
    {
        _snapshotStore = snapshotStore ?? throw new ArgumentNullException(nameof(snapshotStore));
    }

    public Task<ApplicationResult<PublishedConfigurationSnapshot>> GetAsync(
        string applicationId,
        string environment)
    {
        var snapshot = _snapshotStore.GetRequired();
        if (snapshot.GetApp(applicationId) == null)
            return Task.FromResult(
                ApplicationResult<PublishedConfigurationSnapshot>.Failure(ApplicationError.NotFound));

        var entry = snapshot.GetEntry(applicationId, environment);
        if (entry == null)
        {
            // A configured environment without an entry means its data could not be loaded, not that it is empty.
            if (snapshot.ResolveEnvironment(environment) != null)
                throw new NodeSnapshotUnavailableException(
                    $"Published configuration of environment '{environment}' is not available on this node yet.");

            return Task.FromResult(ApplicationResult<PublishedConfigurationSnapshot>.Success(
                new PublishedConfigurationSnapshot("", [])));
        }

        return Task.FromResult(ApplicationResult<PublishedConfigurationSnapshot>.Success(
            new PublishedConfigurationSnapshot(entry.PublishTimelineId, entry.Configs.Select(x => new Config
            {
                Id = x.Id,
                Group = x.Group,
                Key = x.Key,
                Value = x.Value
            }).ToList())));
    }
}

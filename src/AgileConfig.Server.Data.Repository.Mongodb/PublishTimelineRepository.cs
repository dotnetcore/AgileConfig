namespace AgileConfig.Server.Data.Repository.Mongodb;

public class PublishTimelineRepository : MongodbRepository<PublishTimeline, string>, IPublishTimelineRepository
{
    public PublishTimelineRepository(string? connectionString, MongodbTlsOptions tlsOptions = null)
        : base(connectionString, tlsOptions)
    {
    }

    [ActivatorUtilitiesConstructor]
    public PublishTimelineRepository(IConfiguration configuration) : base(configuration)
    {
    }

    public async Task<string> GetLastPublishTimelineNodeIdAsync(string appId, string env)
    {
        var nodes = await QueryPageAsync(x => x.AppId == appId && x.Env == env, 1, 1, nameof(PublishTimeline.Version),
            "DESC");

        return nodes?.FirstOrDefault()?.Id;
    }

    public async Task<List<PublishTimeline>> GetLatestAsync(string env, IReadOnlyCollection<string> appIds,
        int count)
    {
        if (count <= 0 || appIds is { Count: 0 }) return [];

        if (appIds == null)
            return await QueryPageAsync(x => x.Env == env, 1, count, nameof(PublishTimeline.PublishTime), "DESC");

        var ids = appIds.ToList();
        return await QueryPageAsync(x => x.Env == env && ids.Contains(x.AppId), 1, count,
            nameof(PublishTimeline.PublishTime), "DESC");
    }
}
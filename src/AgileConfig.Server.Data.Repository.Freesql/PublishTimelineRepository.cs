using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.Data.Freesql;

namespace AgileConfig.Server.Data.Repository.Freesql;

public class PublishTimelineRepository : FreesqlRepository<PublishTimeline, string>, IPublishTimelineRepository
{
    private readonly IFreeSql freeSql;

    public PublishTimelineRepository(IFreeSql freeSql) : base(freeSql)
    {
        this.freeSql = freeSql;
    }

    public async Task<string> GetLastPublishTimelineNodeIdAsync(string appId, string env)
    {
        var node = await freeSql.Select<PublishTimeline>()
            .Where(x => x.AppId == appId && x.Env == env)
            .OrderByDescending(x => x.Version)
            .FirstAsync();

        return node?.Id;
    }

    public async Task<List<PublishTimeline>> GetLatestAsync(string env, IReadOnlyCollection<string> appIds,
        int count)
    {
        if (count <= 0 || appIds is { Count: 0 }) return [];

        var ids = appIds?.ToList();
        return await freeSql.Select<PublishTimeline>()
            .Where(x => x.Env == env)
            .WhereIf(ids != null, x => ids.Contains(x.AppId))
            .OrderByDescending(x => x.PublishTime)
            .Take(count)
            .ToListAsync();
    }
}
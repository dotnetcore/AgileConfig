using AgileConfig.Server.Data.Entity;

namespace AgileConfig.Server.Data.Abstraction;

public interface IPublishTimelineRepository : IRepository<PublishTimeline, string>
{
    Task<string> GetLastPublishTimelineNodeIdAsync(string appId, string env);

    /// <summary>
    ///     The latest publish records of an environment, newest first.
    /// </summary>
    /// <param name="env">Environment of the records.</param>
    /// <param name="appIds">Only records of these applications; <c>null</c> for every application.</param>
    /// <param name="count">Maximum number of records.</param>
    Task<List<PublishTimeline>> GetLatestAsync(string env, IReadOnlyCollection<string> appIds, int count);
}
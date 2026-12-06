using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.IService;
using AgileConfig.Server.Service;
using AgileConfig.Server.Snapshot;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace ApiSiteTests;

[TestClass]
public class NodeSnapshotTests
{
    private string _directory;

    [TestInitialize]
    public void Initialize()
    {
        _directory = Path.Combine(Path.GetTempPath(), "AgileConfig.NodeSnapshotTests", Guid.NewGuid().ToString("N"));
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    [TestMethod]
    public void Version_DependsOnContent_NotOnOrderOrGenerationTime()
    {
        Assert.AreEqual(Snapshot().Version, Snapshot(reversed: true).Version);
        Assert.AreNotEqual(Snapshot().Version, Snapshot("v2").Version);
    }

    [TestMethod]
    public void ChangedSince_ReportsOnlyEntriesWhoseContentChanged()
    {
        var before = Snapshot();
        var after = Snapshot("v2");

        CollectionAssert.AreEqual(new[] { new NodeSnapshotEntryKey("app-a", "DEV") },
            after.ChangedSince(before).ToArray());
        Assert.IsEmpty(Snapshot(reversed: true).ChangedSince(before));
        Assert.IsNotNull(after.GetEntry("app-a", "dev"));
        Assert.IsNull(after.GetEntry("APP-A", "DEV"));
    }

    [TestMethod]
    public void FileStore_RoundTrips_AndKeepsOnlyTheCurrentAndPreviousVersion()
    {
        var store = new NodeSnapshotFileStore(_directory);
        Assert.IsNull(store.Load());

        store.Save(Snapshot("v1"));
        store.Save(Snapshot("v2"));
        store.Save(Snapshot("v3"));

        var loaded = store.Load();
        Assert.AreEqual(Snapshot("v3").Version, loaded.Version);
        Assert.AreEqual("中文", loaded.GetEntry("app-a", "DEV").Configs.Single(x => x.Key == "k2").Value);
        Assert.IsNull(loaded.GetApp("app-b").Secret);
        CollectionAssert.AreEquivalent(
            new[] { NodeSnapshotFileStore.FileName(Snapshot("v2")), NodeSnapshotFileStore.FileName(Snapshot("v3")) },
            Directory.GetFiles(_directory, "snapshot-*").Select(Path.GetFileName).ToArray());
    }

    [TestMethod]
    public void FileStore_NamesFilesByUtcGenerationTimeAndVersion()
    {
        var store = new NodeSnapshotFileStore(_directory);
        var snapshot = NodeSnapshot.Create(["DEV"], [], [],
            new DateTimeOffset(2026, 5, 6, 23, 7, 8, TimeSpan.FromHours(8)));

        store.Save(snapshot);

        var name = "snapshot-20260506150708-" + snapshot.Version;
        CollectionAssert.AreEqual(new[] { name },
            Directory.GetFiles(_directory, "snapshot-*").Select(Path.GetFileName).ToArray());
        Assert.AreEqual(name, File.ReadAllText(Path.Combine(_directory, "CURRENT")));
        Assert.AreEqual(snapshot.Version, new NodeSnapshotFileStore(_directory).Load().Version);
    }

    [TestMethod]
    public void FileStore_FallsBackToThePreviousVersion_WhenTheCurrentFileIsDamaged()
    {
        var store = new NodeSnapshotFileStore(_directory);
        store.Save(Snapshot("v1"));
        store.Save(Snapshot("v2"));
        var current = Path.Combine(_directory, NodeSnapshotFileStore.FileName(Snapshot("v2")));
        var bytes = File.ReadAllBytes(current);
        bytes[^1] ^= 0xFF;
        File.WriteAllBytes(current, bytes);

        var unusable = new List<string>();
        var loaded = store.Load((file, _) => unusable.Add(file));

        Assert.AreEqual(Snapshot("v1").Version, loaded.Version);
        CollectionAssert.AreEqual(new[] { Path.GetFileName(current) }, unusable);
    }

    [TestMethod]
    public void FileStore_IgnoresInterruptedWrites_AndRecoversWithoutThePointerFile()
    {
        var store = new NodeSnapshotFileStore(_directory);
        store.Save(Snapshot("v1"));
        // What a crash in the middle of the next save leaves behind.
        File.WriteAllText(Path.Combine(_directory, NodeSnapshotFileStore.FileName(Snapshot("v2")) + ".tmp"), "partial");
        File.WriteAllText(Path.Combine(_directory, "CURRENT.tmp"), "snapshot-missing");

        Assert.AreEqual(Snapshot("v1").Version, store.Load().Version);

        File.Delete(Path.Combine(_directory, "CURRENT"));
        Assert.AreEqual(Snapshot("v1").Version, store.Load().Version);
    }

    [TestMethod]
    public void Serializer_RejectsFormatsItDoesNotKnow()
    {
        var file = NodeSnapshotSerializer.Serialize(Snapshot());

        Assert.Throws<NodeSnapshotFormatException>(() =>
            NodeSnapshotSerializer.Deserialize(RewriteHeader(file, "\"format\":1", "\"format\":2")));
        Assert.Throws<NodeSnapshotFormatException>(() => NodeSnapshotSerializer.Deserialize(
            RewriteHeader(file, "\"encryption\":\"none\"", "\"encryption\":\"aes-256-gcm\"")));
        Assert.Throws<NodeSnapshotFormatException>(() => NodeSnapshotSerializer.Deserialize("no header"u8.ToArray()));
        Assert.AreEqual(Snapshot().Version, NodeSnapshotSerializer.Deserialize(file).Version);
    }

    [TestMethod]
    public async Task Builder_MergesInheritedApplicationsInOrder_AndLeavesOutDisabledOnes()
    {
        var database = new FakeDatabase();
        database.Apps.AddRange([App("base"), App("off", false), App("child")]);
        database.Inheritances.AddRange([Inherits("child", "base", 1), Inherits("child", "off", 0)]);
        database.Publish("base", "DEV", ("", "k1", "base"), ("", "shared", "base"));
        database.Publish("off", "DEV", ("", "k9", "off"));
        database.Publish("child", "DEV", ("", "shared", "child-old"));
        database.Publish("child", "DEV", ("", "shared", "child"), ("g", "k2", "child"));

        var snapshot = await database.Builder().BuildAsync(new NodeSnapshotBuildState(), null, [], true,
            CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "base", "child" }, snapshot.Apps.Select(x => x.Id).ToArray());
        var child = snapshot.GetEntry("child", "DEV");
        CollectionAssert.AreEqual(new[] { "g:k2=child", "k1=base", "shared=child" },
            child.Configs.Select(x => $"{x.FullKey}={x.Value}").ToArray());
        Assert.AreEqual($"{database.LatestRelease("base", "DEV")}|{database.LatestRelease("child", "DEV")}",
            child.PublishTimelineId);
        Assert.AreEqual(database.LatestRelease("base", "DEV"), snapshot.GetEntry("base", "DEV").PublishTimelineId);
        // Nothing is published in TEST: the entries exist and are empty, as the database reads report.
        Assert.IsEmpty(snapshot.GetEntry("child", "TEST").Configs);
        Assert.AreEqual("|", snapshot.GetEntry("child", "TEST").PublishTimelineId);
        Assert.IsNull(snapshot.GetApp("off"));
    }

    [TestMethod]
    public async Task Builder_ReadsOnlyWhatChanged_AndFindsReleasesItWasNotToldAbout()
    {
        var database = new FakeDatabase();
        database.Apps.AddRange([App("a"), App("b")]);
        database.Publish("a", "DEV", ("", "k", "a1"));
        database.Publish("b", "DEV", ("", "k", "b1"));
        var builder = database.Builder();
        var state = new NodeSnapshotBuildState();
        var first = await builder.BuildAsync(state, null, [], true, CancellationToken.None);

        // Nothing changed: a periodic check reads no configuration.
        database.ClearInvocations();
        var unchanged = await builder.BuildAsync(state, first, [], true, CancellationToken.None);
        Assert.AreEqual(first.Version, unchanged.Version);
        Assert.AreEqual(0, database.PublishedReads("DEV"));

        // An announced release: only that application is read again.
        database.Publish("a", "DEV", ("", "k", "a2"));
        database.ClearInvocations();
        var announced = await builder.BuildAsync(state, first, [new NodeSnapshotEntryKey("a", "DEV")], false,
            CancellationToken.None);
        Assert.AreEqual("a2", announced.GetEntry("a", "DEV").Configs.Single().Value);
        Assert.AreEqual(1, database.PublishedReads("DEV"));
        Assert.AreEqual(0, database.PublishedReads("TEST"));

        // A release nobody announced is found by the periodic check.
        database.Publish("b", "DEV", ("", "k", "b2"));
        var verified = await builder.BuildAsync(state, announced, [], true, CancellationToken.None);
        Assert.AreEqual("b2", verified.GetEntry("b", "DEV").Configs.Single().Value);
        Assert.AreEqual("a2", verified.GetEntry("a", "DEV").Configs.Single().Value);
    }

    [TestMethod]
    public async Task Builder_KeepsThePreviousContentOfAnEnvironmentItCannotRead()
    {
        var database = new FakeDatabase();
        database.Apps.Add(App("a"));
        database.Publish("a", "DEV", ("", "k", "dev1"));
        database.Publish("a", "TEST", ("", "k", "test1"));
        var builder = database.Builder();
        var state = new NodeSnapshotBuildState();
        var first = await builder.BuildAsync(state, null, [], true, CancellationToken.None);

        database.Unreachable.Add("TEST");
        database.Publish("a", "DEV", ("", "k", "dev2"));
        database.Publish("a", "TEST", ("", "k", "test2"));
        var degraded = await builder.BuildAsync(state, first, [], true, CancellationToken.None);
        Assert.AreEqual("dev2", degraded.GetEntry("a", "DEV").Configs.Single().Value);
        Assert.AreEqual("test1", degraded.GetEntry("a", "TEST").Configs.Single().Value);

        // After a restart nothing is cached: the saved snapshot provides the unreadable environment.
        var restarted = await builder.BuildAsync(new NodeSnapshotBuildState(), first, [], true,
            CancellationToken.None);
        Assert.AreEqual("test1", restarted.GetEntry("a", "TEST").Configs.Single().Value);

        // Without any earlier content the environment has no entry, rather than an empty configuration.
        var nothingKnown = await builder.BuildAsync(new NodeSnapshotBuildState(), null, [], true,
            CancellationToken.None);
        Assert.IsNull(nothingKnown.GetEntry("a", "TEST"));
        Assert.AreEqual("TEST", nothingKnown.ResolveEnvironment("test"));

        database.Unreachable.Clear();
        var recovered = await builder.BuildAsync(state, degraded, [], true, CancellationToken.None);
        Assert.AreEqual("test2", recovered.GetEntry("a", "TEST").Configs.Single().Value);
    }

    private static NodeSnapshot Snapshot(string value = "v1", bool reversed = false)
    {
        NodeSnapshotApp[] apps = [new("app-a", "secret-a"), new("app-b", null)];
        NodeSnapshotConfig[] configs = [new("1", "", "k1", value), new("2", "g", "k2", "中文")];
        NodeSnapshotEntry[] entries =
        [
            new("app-a", "DEV", "t1", reversed ? Enumerable.Reverse(configs) : configs),
            new("app-b", "DEV", "", [])
        ];

        return NodeSnapshot.Create(["DEV", "TEST"],
            reversed ? Enumerable.Reverse(apps) : apps,
            reversed ? Enumerable.Reverse(entries) : entries,
            DateTimeOffset.UnixEpoch.AddDays(reversed ? 1 : 0));
    }

    private static byte[] RewriteHeader(byte[] file, string oldValue, string newValue)
    {
        var headerLength = Array.IndexOf(file, (byte)'\n');
        var header = Encoding.UTF8.GetString(file, 0, headerLength);
        Assert.Contains(oldValue, header);
        return [.. Encoding.UTF8.GetBytes(header.Replace(oldValue, newValue)), .. file.AsSpan(headerLength)];
    }

    private static App App(string id, bool enabled = true)
    {
        return new App { Id = id, Secret = id + "-secret", Enabled = enabled };
    }

    private static AppInheritanced Inherits(string appId, string inheritedAppId, int sort)
    {
        return new AppInheritanced
            { Id = Guid.NewGuid().ToString("N"), AppId = appId, InheritancedAppId = inheritedAppId, Sort = sort };
    }

    /// <summary>
    ///     In-memory tables behind mocked repositories, with releases stored the way ConfigService.Publish stores them.
    /// </summary>
    private sealed class FakeDatabase
    {
        private readonly Dictionary<string, Mock<IConfigPublishedRepository>> _published = new();
        private readonly List<ConfigPublished> _publishedRows = [];
        private readonly List<PublishTimeline> _releases = [];
        private DateTime _clock = new(2026, 1, 1);

        public List<App> Apps { get; } = [];
        public List<AppInheritanced> Inheritances { get; } = [];
        public HashSet<string> Unreachable { get; } = [];

        public void Publish(string appId, string env, params (string Group, string Key, string Value)[] configs)
        {
            var version = _releases.Count(x => x.AppId == appId && x.Env == env) + 1;
            var release = new PublishTimeline
            {
                Id = $"{appId}-{env}-{version}", AppId = appId, Env = env, Version = version,
                PublishTime = _clock = _clock.AddSeconds(1)
            };
            _releases.Add(release);
            _publishedRows.RemoveAll(x => x.AppId == appId && x.Env == env);
            _publishedRows.AddRange(configs.Select(x => new ConfigPublished
            {
                Id = Guid.NewGuid().ToString("N"), ConfigId = $"{appId}-{x.Group}-{x.Key}", AppId = appId, Env = env,
                Group = x.Group, Key = x.Key, Value = x.Value, Status = ConfigStatus.Enabled,
                PublishTimelineId = release.Id, Version = version
            }));
        }

        public string LatestRelease(string appId, string env)
        {
            return _releases.Where(x => x.AppId == appId && x.Env == env).OrderByDescending(x => x.Version).First().Id;
        }

        public int PublishedReads(string env)
        {
            return _published.TryGetValue(env, out var repository) ? repository.Invocations.Count(x =>
                x.Method.Name == nameof(IConfigPublishedRepository.QueryAsync)) : 0;
        }

        public void ClearInvocations()
        {
            foreach (var repository in _published.Values) repository.Invocations.Clear();
        }

        public NodeSnapshotBuilder Builder()
        {
            var settings = new Mock<ISettingService>();
            settings.Setup(x => x.GetEnvironmentList()).ReturnsAsync(new[] { "DEV", "TEST" });
            var apps = new Mock<IAppRepository>();
            apps.Setup(x => x.AllAsync()).ReturnsAsync(() => Apps.ToList());
            var inheritances = new Mock<IAppInheritancedRepository>();
            inheritances.Setup(x => x.AllAsync()).ReturnsAsync(() => Inheritances.ToList());

            return new NodeSnapshotBuilder(settings.Object, apps.Object, inheritances.Object,
                env => Reachable(env, PublishedRepository(env)),
                env => Reachable(env, ReleaseRepository()),
                TimeProvider.System, NullLogger<NodeSnapshotBuilder>.Instance);
        }

        private T Reachable<T>(string env, T repository)
        {
            return Unreachable.Contains(env) ? throw new TimeoutException() : repository;
        }

        private IConfigPublishedRepository PublishedRepository(string env)
        {
            if (!_published.TryGetValue(env, out var repository))
            {
                repository = new Mock<IConfigPublishedRepository>();
                repository.Setup(x => x.QueryAsync(It.IsAny<Expression<Func<ConfigPublished, bool>>>()))
                    .ReturnsAsync((Expression<Func<ConfigPublished, bool>> filter) =>
                        _publishedRows.Where(filter.Compile()).ToList());
                _published[env] = repository;
            }

            return repository.Object;
        }

        private IPublishTimelineRepository ReleaseRepository()
        {
            var repository = new Mock<IPublishTimelineRepository>();
            repository.Setup(x => x.CountAsync(It.IsAny<Expression<Func<PublishTimeline, bool>>>()))
                .ReturnsAsync((Expression<Func<PublishTimeline, bool>> filter) => _releases.LongCount(filter.Compile()));
            repository.Setup(x => x.QueryAsync(It.IsAny<Expression<Func<PublishTimeline, bool>>>()))
                .ReturnsAsync((Expression<Func<PublishTimeline, bool>> filter) =>
                    _releases.Where(filter.Compile()).ToList());
            repository.Setup(x => x.QueryPageAsync(It.IsAny<Expression<Func<PublishTimeline, bool>>>(), 1, 1,
                    nameof(PublishTimeline.PublishTime), "DESC"))
                .ReturnsAsync((Expression<Func<PublishTimeline, bool>> filter, int _, int _, string _, string _) =>
                    _releases.Where(filter.Compile()).OrderByDescending(x => x.PublishTime).Take(1).ToList());
            repository.Setup(x => x.GetLastPublishTimelineNodeIdAsync(It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((string appId, string env) => _releases.Where(x => x.AppId == appId && x.Env == env)
                    .OrderByDescending(x => x.Version).FirstOrDefault()?.Id);
            return repository.Object;
        }
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AgileConfig.Server.Snapshot;

public sealed record NodeSnapshotApp(string Id, string? Secret);

public sealed record NodeSnapshotConfig(string? Id, string? Group, string Key, string? Value)
{
    public string FullKey => string.IsNullOrEmpty(Group) ? Key : $"{Group}:{Key}";
}

public readonly record struct NodeSnapshotEntryKey(string AppId, string Env);

/// <summary>
///     Published configuration of one application in one environment, with inherited applications already merged.
/// </summary>
public sealed class NodeSnapshotEntry
{
    private string? _legacyMd5;

    public NodeSnapshotEntry(string appId, string env, string? publishTimelineId,
        IEnumerable<NodeSnapshotConfig> configs)
    {
        AppId = appId;
        Env = env;
        PublishTimelineId = publishTimelineId ?? "";
        Configs = configs.OrderBy(x => x.FullKey, StringComparer.Ordinal)
            .ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
    }

    public string AppId { get; }
    public string Env { get; }
    public string PublishTimelineId { get; }
    public IReadOnlyList<NodeSnapshotConfig> Configs { get; }

    /// <summary>
    ///     Version value expected by clients 1.7.6 and earlier.
    /// </summary>
    public string LegacyMd5 => _legacyMd5 ??= ComputeLegacyMd5(Configs);

    public bool ContentEquals(NodeSnapshotEntry other)
    {
        return PublishTimelineId == other.PublishTimelineId && Configs.SequenceEqual(other.Configs);
    }

    public static string ComputeLegacyMd5(IEnumerable<NodeSnapshotConfig> configs)
    {
        var list = configs as IReadOnlyCollection<NodeSnapshotConfig> ?? configs.ToArray();
        var keys = string.Join('&', list.Select(x => x.FullKey).OrderBy(x => x, StringComparer.Ordinal));
        var values = string.Join('&', list.Select(x => x.Value).OrderBy(x => x, StringComparer.Ordinal));
        return Convert.ToHexString(MD5.HashData(Encoding.ASCII.GetBytes($"{keys}&{values}")));
    }
}

/// <summary>
///     Immutable set of everything a node needs to serve configuration clients.
/// </summary>
public sealed class NodeSnapshot
{
    private readonly Dictionary<string, NodeSnapshotApp> _apps = new(StringComparer.Ordinal);
    private readonly Dictionary<NodeSnapshotEntryKey, NodeSnapshotEntry> _entries = new();

    private NodeSnapshot(DateTimeOffset generatedAt, string[] environments, NodeSnapshotApp[] apps,
        NodeSnapshotEntry[] entries)
    {
        GeneratedAt = generatedAt;
        Environments = environments;
        Apps = apps;
        Entries = entries;

        foreach (var app in apps)
            if (!_apps.TryAdd(app.Id, app))
                throw new InvalidDataException($"The snapshot contains application '{app.Id}' more than once.");
        foreach (var entry in entries)
            if (!_entries.TryAdd(Key(entry.AppId, entry.Env), entry))
                throw new InvalidDataException(
                    $"The snapshot contains '{entry.AppId}' in '{entry.Env}' more than once.");

        Version = Convert.ToHexStringLower(SHA256.HashData(ContentBytes()));
    }

    /// <summary>
    ///     SHA-256 of the content. The generation time is not part of it.
    /// </summary>
    public string Version { get; }

    public DateTimeOffset GeneratedAt { get; }
    public IReadOnlyList<string> Environments { get; }
    public IReadOnlyList<NodeSnapshotApp> Apps { get; }
    public IReadOnlyList<NodeSnapshotEntry> Entries { get; }

    public static NodeSnapshot Create(IEnumerable<string> environments, IEnumerable<NodeSnapshotApp> apps,
        IEnumerable<NodeSnapshotEntry> entries, DateTimeOffset generatedAt)
    {
        return new NodeSnapshot(generatedAt,
            environments.ToArray(),
            apps.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray(),
            entries.OrderBy(x => x.AppId, StringComparer.Ordinal)
                .ThenBy(x => x.Env.ToUpperInvariant(), StringComparer.Ordinal).ToArray());
    }

    public NodeSnapshotApp? GetApp(string? appId)
    {
        return appId != null && _apps.TryGetValue(appId, out var app) ? app : null;
    }

    public NodeSnapshotEntry? GetEntry(string? appId, string? env)
    {
        return appId != null && env != null && _entries.TryGetValue(Key(appId, env), out var entry) ? entry : null;
    }

    /// <summary>
    ///     Returns the configured name of an environment, ignoring case, or null when it is not configured.
    /// </summary>
    public string? ResolveEnvironment(string? env)
    {
        return Environments.FirstOrDefault(x => string.Equals(x, env, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Entries of this snapshot that differ from <paramref name="previous" />.
    /// </summary>
    public IReadOnlyList<NodeSnapshotEntryKey> ChangedSince(NodeSnapshot previous)
    {
        if (previous.Version == Version) return [];

        return Entries.Where(x => previous.GetEntry(x.AppId, x.Env)?.ContentEquals(x) != true)
            .Select(x => new NodeSnapshotEntryKey(x.AppId, x.Env)).ToArray();
    }

    internal void WriteContent(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteStartArray("environments");
        foreach (var environment in Environments) writer.WriteStringValue(environment);
        writer.WriteEndArray();

        writer.WriteStartArray("apps");
        foreach (var app in Apps)
        {
            writer.WriteStartObject();
            writer.WriteString("id", app.Id);
            writer.WriteString("secret", app.Secret);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("entries");
        foreach (var entry in Entries)
        {
            writer.WriteStartObject();
            writer.WriteString("appId", entry.AppId);
            writer.WriteString("env", entry.Env);
            writer.WriteString("publishTimelineId", entry.PublishTimelineId);
            writer.WriteStartArray("configs");
            foreach (var config in entry.Configs)
            {
                writer.WriteStartObject();
                writer.WriteString("id", config.Id);
                writer.WriteString("group", config.Group);
                writer.WriteString("key", config.Key);
                writer.WriteString("value", config.Value);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    internal static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private byte[] ContentBytes()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            WriteContent(writer);
        }

        return stream.ToArray();
    }

    private static NodeSnapshotEntryKey Key(string appId, string env)
    {
        return new NodeSnapshotEntryKey(appId, env.ToUpperInvariant());
    }
}

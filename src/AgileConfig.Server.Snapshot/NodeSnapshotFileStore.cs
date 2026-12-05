using System.Text;

namespace AgileConfig.Server.Snapshot;

/// <summary>
///     Keeps the current snapshot and the one before it in a directory.
///     The CURRENT file names the snapshot in use and is replaced atomically.
/// </summary>
public sealed class NodeSnapshotFileStore(string directory)
{
    private const string CurrentFileName = "CURRENT";
    private const string SnapshotPrefix = "snapshot-";
    private const string TempSuffix = ".tmp";

    public string Directory { get; } = directory;

    /// <summary>
    ///     Loads the current snapshot, falling back to the previous one when the current file is unusable.
    /// </summary>
    public NodeSnapshot? Load(Action<string, Exception>? onUnusableFile = null)
    {
        if (!System.IO.Directory.Exists(Directory)) return null;

        var current = ReadCurrentName();
        var names = SnapshotFiles().Where(x => x != current)
            .OrderByDescending(x => File.GetLastWriteTimeUtc(Path.Combine(Directory, x))).ToList();
        if (current != null) names.Insert(0, current);

        foreach (var name in names)
            try
            {
                return NodeSnapshotSerializer.Deserialize(File.ReadAllBytes(Path.Combine(Directory, name)));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                                  or NodeSnapshotFormatException)
            {
                onUnusableFile?.Invoke(name, exception);
            }

        return null;
    }

    public void Save(NodeSnapshot snapshot)
    {
        System.IO.Directory.CreateDirectory(Directory);

        var name = SnapshotPrefix + snapshot.Version;
        var path = Path.Combine(Directory, name);
        var previous = ReadCurrentName();

        var temp = path + TempSuffix;
        WriteDurably(temp, NodeSnapshotSerializer.Serialize(snapshot));
        NodeSnapshotSerializer.Deserialize(File.ReadAllBytes(temp));
        File.Move(temp, path, true);

        var currentTemp = Path.Combine(Directory, CurrentFileName + TempSuffix);
        WriteDurably(currentTemp, Encoding.UTF8.GetBytes(name));
        File.Move(currentTemp, Path.Combine(Directory, CurrentFileName), true);

        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, SnapshotPrefix + "*"))
        {
            var fileName = Path.GetFileName(file);
            if (fileName == name || fileName == previous) continue;
            try
            {
                File.Delete(file);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private IEnumerable<string> SnapshotFiles()
    {
        return System.IO.Directory.EnumerateFiles(Directory, SnapshotPrefix + "*")
            .Select(x => Path.GetFileName(x)!)
            .Where(x => !x.EndsWith(TempSuffix, StringComparison.Ordinal));
    }

    private string? ReadCurrentName()
    {
        var path = Path.Combine(Directory, CurrentFileName);
        if (!File.Exists(path)) return null;

        try
        {
            var name = File.ReadAllText(path, Encoding.UTF8).Trim();
            return name.StartsWith(SnapshotPrefix, StringComparison.Ordinal) && name == Path.GetFileName(name)
                ? name
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void WriteDurably(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(true);
    }
}

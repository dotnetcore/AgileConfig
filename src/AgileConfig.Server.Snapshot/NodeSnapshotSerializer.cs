using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace AgileConfig.Server.Snapshot;

public sealed class NodeSnapshotFormatException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>
///     Snapshot file format: one JSON header line, then the payload.
///     The header names the format version, compression, encryption and the SHA-256 of the payload,
///     so later formats (for example encrypted payloads) can be told apart before the payload is read.
/// </summary>
public static class NodeSnapshotSerializer
{
    public const int FormatVersion = 1;

    public static byte[] Serialize(NodeSnapshot snapshot)
    {
        using var payload = new MemoryStream();
        using (var gzip = new GZipStream(payload, CompressionLevel.Optimal, true))
        using (var writer = new Utf8JsonWriter(gzip, NodeSnapshot.WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("version", snapshot.Version);
            writer.WriteString("generatedAt", snapshot.GeneratedAt);
            writer.WritePropertyName("content");
            snapshot.WriteContent(writer);
            writer.WriteEndObject();
        }

        var payloadBytes = payload.ToArray();
        using var file = new MemoryStream();
        using (var writer = new Utf8JsonWriter(file))
        {
            writer.WriteStartObject();
            writer.WriteNumber("format", FormatVersion);
            writer.WriteString("compression", "gzip");
            writer.WriteString("encryption", "none");
            writer.WriteString("sha256", Convert.ToHexStringLower(SHA256.HashData(payloadBytes)));
            writer.WriteEndObject();
        }

        file.WriteByte((byte)'\n');
        file.Write(payloadBytes);
        return file.ToArray();
    }

    public static NodeSnapshot Deserialize(byte[] data)
    {
        try
        {
            var headerLength = Array.IndexOf(data, (byte)'\n');
            if (headerLength < 0) throw new NodeSnapshotFormatException("The snapshot file has no header.");

            string compression;
            string checksum;
            using (var header = JsonDocument.Parse(data.AsMemory(0, headerLength)))
            {
                var format = header.RootElement.GetProperty("format").GetInt32();
                if (format != FormatVersion)
                    throw new NodeSnapshotFormatException($"Snapshot format {format} is not supported.");

                var encryption = header.RootElement.GetProperty("encryption").GetString();
                if (encryption != "none")
                    throw new NodeSnapshotFormatException($"Snapshot encryption '{encryption}' is not supported.");

                compression = header.RootElement.GetProperty("compression").GetString() ?? "";
                checksum = header.RootElement.GetProperty("sha256").GetString() ?? "";
            }

            var payload = data.AsSpan(headerLength + 1);
            if (!string.Equals(checksum, Convert.ToHexStringLower(SHA256.HashData(payload)),
                    StringComparison.OrdinalIgnoreCase))
                throw new NodeSnapshotFormatException("The snapshot file is damaged: its checksum does not match.");

            using var document = JsonDocument.Parse(Decompress(payload, compression));
            var root = document.RootElement;
            var content = root.GetProperty("content");
            var snapshot = NodeSnapshot.Create(
                content.GetProperty("environments").EnumerateArray().Select(x => x.GetString()!),
                content.GetProperty("apps").EnumerateArray().Select(x =>
                    new NodeSnapshotApp(x.GetProperty("id").GetString()!, x.GetProperty("secret").GetString())),
                content.GetProperty("entries").EnumerateArray().Select(x => new NodeSnapshotEntry(
                    x.GetProperty("appId").GetString()!,
                    x.GetProperty("env").GetString()!,
                    x.GetProperty("publishTimelineId").GetString(),
                    x.GetProperty("configs").EnumerateArray().Select(c => new NodeSnapshotConfig(
                        c.GetProperty("id").GetString(),
                        c.GetProperty("group").GetString(),
                        c.GetProperty("key").GetString()!,
                        c.GetProperty("value").GetString())).ToArray())).ToArray(),
                root.GetProperty("generatedAt").GetDateTimeOffset());

            if (snapshot.Version != root.GetProperty("version").GetString())
                throw new NodeSnapshotFormatException(
                    "The snapshot file is inconsistent: its content does not match its version.");

            return snapshot;
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException
                                              or KeyNotFoundException or InvalidOperationException
                                              or FormatException or ArgumentException)
        {
            throw new NodeSnapshotFormatException("The snapshot file cannot be read.", exception);
        }
    }

    private static byte[] Decompress(ReadOnlySpan<byte> payload, string compression)
    {
        switch (compression)
        {
            case "none":
                return payload.ToArray();
            case "gzip":
                using (var input = new MemoryStream(payload.ToArray()))
                using (var gzip = new GZipStream(input, CompressionMode.Decompress))
                using (var output = new MemoryStream())
                {
                    gzip.CopyTo(output);
                    return output.ToArray();
                }
            default:
                throw new NodeSnapshotFormatException($"Snapshot compression '{compression}' is not supported.");
        }
    }
}

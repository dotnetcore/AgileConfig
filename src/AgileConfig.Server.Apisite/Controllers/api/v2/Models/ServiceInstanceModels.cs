using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using AgileConfig.Server.Data.Entity;

namespace AgileConfig.Server.Apisite.Controllers.api.v2.Models;

// The service instance representations keep the field names and the numeric status of the 1.x registry API
// (/api/registercenter), so the client SDK can use its existing models with the v2 endpoints.

/// <summary>
///     A service instance in a list: the fields of a 1.x service list entry plus the instance id. Service nodes
///     answer list reads from their copy of the registry, so it holds no heartbeat times, which change constantly.
/// </summary>
public sealed class ServiceInstanceListItem
{
    public string Id { get; init; }
    public string ServiceId { get; init; }
    public string ServiceName { get; init; }
    public string Ip { get; init; }
    public int? Port { get; init; }
    public List<string> MetaData { get; init; } = [];
    public ServiceStatus Status { get; init; }
}

public sealed class ServiceInstanceResource
{
    public string Id { get; init; }
    public string ServiceId { get; init; }
    public string ServiceName { get; init; }
    public string Ip { get; init; }
    public int? Port { get; init; }
    public List<string> MetaData { get; init; } = [];
    public ServiceStatus Status { get; init; }
    public string HeartBeatMode { get; init; }
    public string CheckUrl { get; init; }
    public string AlarmUrl { get; init; }
    public DateTime? RegisterTime { get; init; }
    public DateTime? LastHeartBeat { get; init; }
}

public sealed class RegisterServiceInstanceRequest : IValidatableObject
{
    public const int MetadataMaxLength = 2000;

    [Required, MaxLength(100)]
    public string ServiceId { get; init; }

    [Required, MaxLength(100)]
    public string ServiceName { get; init; }

    [MaxLength(100)]
    public string Ip { get; init; }

    [Range(1, 65535)]
    public int? Port { get; init; }

    public List<string> MetaData { get; init; } = [];

    [MaxLength(2000)]
    public string CheckUrl { get; init; }

    [MaxLength(2000)]
    public string AlarmUrl { get; init; }

    /// <summary>client, server or none; omitted means none, as in the 1.x registry API.</summary>
    [RegularExpression("^(client|server|none)$")]
    public string HeartBeatMode { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var metadataJson = JsonSerializer.Serialize(MetaData ?? []);
        if (metadataJson.Length > MetadataMaxLength)
        {
            yield return new ValidationResult(
                $"Serialized metadata cannot exceed {MetadataMaxLength} characters.",
                [nameof(MetaData)]);
        }
    }
}

public sealed class HeartbeatResource
{
    public string Id { get; init; }
    public DateTime ReceivedAt { get; init; }

    /// <summary>
    ///     Version of the whole service list, the same value as the data of a 1.x heartbeat reply: the MD5 the
    ///     client SDK computes from the list it fetched.
    /// </summary>
    public string ServicesVersion { get; init; }
}

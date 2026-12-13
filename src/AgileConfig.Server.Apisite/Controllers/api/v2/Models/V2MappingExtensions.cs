using System;
using System.Collections.Generic;
using AgileConfig.Server.Application;
using AgileConfig.Server.Data.Entity;
using Newtonsoft.Json;

namespace AgileConfig.Server.Apisite.Controllers.api.v2.Models;

internal static class V2MappingExtensions
{
    public static ApplicationResource ToV2Resource(this App app, IReadOnlyList<string> inheritsFrom)
    {
        return new ApplicationResource
        {
            Id = app.Id,
            Name = app.Name,
            Group = app.Group,
            Enabled = app.Enabled,
            IsInheritanceSource = app.Type == AppType.Inheritance,
            InheritsFrom = inheritsFrom,
            Creator = app.Creator,
            CreatedAt = app.CreateTime,
            UpdatedAt = app.UpdateTime
        };
    }

    public static ConfigurationResource ToV2Resource(this Config config)
    {
        return new ConfigurationResource
        {
            Id = config.Id,
            ApplicationId = config.AppId,
            Environment = config.Env,
            Group = config.Group,
            Key = config.Key,
            Value = config.Value,
            Description = config.Description,
            Status = config.Status.ToString(),
            PublicationStatus = config.OnlineStatus.ToString(),
            ChangeType = config.EditStatus.ToString(),
            CreatedAt = config.CreateTime,
            UpdatedAt = config.UpdateTime
        };
    }

    public static ReleaseResource ToV2Resource(this PublishTimeline timeline)
    {
        return new ReleaseResource
        {
            Id = timeline.Id,
            ApplicationId = timeline.AppId,
            Environment = timeline.Env,
            Version = timeline.Version,
            Log = timeline.Log,
            PublishedBy = timeline.PublishUserName ?? timeline.PublishUserId,
            PublishedAt = timeline.PublishTime
        };
    }

    public static NodeResource ToV2Resource(this NodeInfo node)
    {
        return new NodeResource
        {
            Id = node.Id,
            Role = node.Role,
            Address = node.Address,
            SnapshotVersion = node.SnapshotVersion,
            ClientCount = node.ClientCount,
            ConnectedAt = node.ConnectedAt,
            LastHeartbeatAt = node.LastHeartbeatAt,
            LastReportAt = node.LastReportAt,
            Online = node.Online
        };
    }
    public static ServiceInstanceResource ToV2Resource(this ServiceInfo instance)
    {
        return new ServiceInstanceResource
        {
            Id = instance.Id,
            ServiceId = instance.ServiceId,
            ServiceName = instance.ServiceName,
            Ip = instance.Ip,
            Port = instance.Port,
            MetaData = ParseMetaData(instance.MetaData),
            Status = instance.Status,
            HeartBeatMode = instance.HeartBeatMode,
            CheckUrl = instance.CheckUrl,
            AlarmUrl = instance.AlarmUrl,
            RegisterTime = instance.RegisterTime,
            LastHeartBeat = instance.LastHeartBeat
        };
    }

    public static ServiceInstanceListItem ToV2ListItem(this ServiceInfo instance)
    {
        return new ServiceInstanceListItem
        {
            Id = instance.Id,
            ServiceId = instance.ServiceId,
            ServiceName = instance.ServiceName,
            Ip = instance.Ip,
            Port = instance.Port,
            MetaData = ParseMetaData(instance.MetaData),
            Status = instance.Status
        };
    }

    private static List<string> ParseMetaData(string metaData)
    {
        if (string.IsNullOrEmpty(metaData)) return [];
        try
        {
            return JsonConvert.DeserializeObject<List<string>>(metaData) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

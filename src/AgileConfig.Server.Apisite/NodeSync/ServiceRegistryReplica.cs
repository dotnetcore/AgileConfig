using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using AgileConfig.Server.Apisite.Controllers.api.Models;
using AgileConfig.Server.Apisite.Controllers.api.v2.Models;
using AgileConfig.Server.Common;
using AgileConfig.Server.Data.Entity;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>A service list response body, with its ETag for the v2 list reads (null for the 1.x ones).</summary>
public sealed record ServiceRegistryBody(byte[] Body, string ETag);

/// <summary>
///     The service list as both registry APIs return it. The management node builds it for the v2 list reads and
///     for <c>/nodesync/registry</c> (body <see cref="Payload" />, ETag <see cref="ETag" />); a service node builds it
///     from that body and answers the 1.x and v2 list reads from it, with the same bytes as the management node.
/// </summary>
public sealed class ServiceRegistryList
{
    /// <summary>Same JSON as the MVC controllers: camelCase names, enums as numbers, nulls written.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private const string V1ListPath = "/api/registercenter/services";
    private const string V2ListPath = "/api/v2/service-instances";

    private readonly Lazy<ServiceRegistryBody> _v2Healthy;
    private readonly Lazy<ServiceRegistryBody> _v2Unhealthy;
    private readonly Lazy<byte[]> _v1Online;
    private readonly Lazy<byte[]> _v1Offline;
    private readonly ServiceRegistryBody _v2All;
    private readonly IReadOnlyList<ServiceInstanceListItem> _sorted;

    private ServiceRegistryList(IReadOnlyList<ServiceInstanceListItem> items)
    {
        // The 1.x reads keep the order of the management node's database, as before; the v2 list is sorted, so
        // its bytes and ETag do not depend on that order.
        Items = items;
        Payload = JsonSerializer.SerializeToUtf8Bytes(Items, JsonOptions);
        var v1 = Items.Select(ToV1).ToList();
        Version = ComputeVersion(v1);
        V1All = JsonSerializer.SerializeToUtf8Bytes(v1, JsonOptions);
        _v1Online = new Lazy<byte[]>(() =>
            JsonSerializer.SerializeToUtf8Bytes(v1.Where(x => x.Status == ServiceStatus.Healthy), JsonOptions));
        _v1Offline = new Lazy<byte[]>(() =>
            JsonSerializer.SerializeToUtf8Bytes(v1.Where(x => x.Status == ServiceStatus.Unhealthy), JsonOptions));
        _sorted = Items.OrderBy(x => x.ServiceId, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal)
            .ToList();
        _v2All = V2Body(_sorted);
        _v2Healthy = new Lazy<ServiceRegistryBody>(() => V2Body(_sorted.Where(x => x.Status == ServiceStatus.Healthy)));
        _v2Unhealthy =
            new Lazy<ServiceRegistryBody>(() => V2Body(_sorted.Where(x => x.Status == ServiceStatus.Unhealthy)));
    }

    /// <summary>
    ///     Version of the list as the 1.x registry defines it: the MD5 that heartbeats return and that the client SDK
    ///     computes from the list it fetched. It does not cover the instance ids.
    /// </summary>
    public string Version { get; }

    /// <summary>Quoted entity tag of the unfiltered v2 list; changes with any of its fields, ids included.</summary>
    public string ETag => _v2All.ETag;

    /// <summary>The instances in the order of the management node's database.</summary>
    public IReadOnlyList<ServiceInstanceListItem> Items { get; }

    /// <summary>Body of <c>/nodesync/registry</c>: <see cref="Items" /> as JSON.</summary>
    public byte[] Payload { get; }

    /// <summary>Body of <c>GET /api/registercenter/services</c>.</summary>
    public byte[] V1All { get; }

    public static ServiceRegistryList From(IEnumerable<ServiceInstanceListItem> items)
    {
        return new ServiceRegistryList((items ?? []).ToList());
    }

    /// <summary>The v2 list body, all instances or those with the given status.</summary>
    public ServiceRegistryBody V2List(ServiceStatus? status)
    {
        return status switch
        {
            null => _v2All,
            ServiceStatus.Healthy => _v2Healthy.Value,
            _ => _v2Unhealthy.Value
        };
    }

    /// <summary>
    ///     The body for a service list read: <c>GET /api/registercenter/services</c>, <c>/services/online</c> or
    ///     <c>/services/offline</c> (1.x), or <c>GET /api/v2/service-instances</c> with an optional valid
    ///     <c>status</c> (v2); null for any other request.
    /// </summary>
    public ServiceRegistryBody ResponseFor(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method)) return null;
        var path = request.Path.Value?.TrimEnd('/');
        if (string.Equals(path, V1ListPath, StringComparison.OrdinalIgnoreCase))
            return new ServiceRegistryBody(V1All, null);
        if (string.Equals(path, V1ListPath + "/online", StringComparison.OrdinalIgnoreCase))
            return new ServiceRegistryBody(_v1Online.Value, null);
        if (string.Equals(path, V1ListPath + "/offline", StringComparison.OrdinalIgnoreCase))
            return new ServiceRegistryBody(_v1Offline.Value, null);
        if (!string.Equals(path, V2ListPath, StringComparison.OrdinalIgnoreCase)) return null;

        // An invalid filter is left to the management node, which answers it with its validation problem.
        var status = request.Query["status"];
        if (status.Count > 1 || !TryParseStatus(status.ToString(), out var filter)) return null;
        return V2List(filter);
    }

    /// <summary>Parses the <c>status</c> filter of the v2 list: empty, or a status name or number.</summary>
    public static bool TryParseStatus(string value, out ServiceStatus? status)
    {
        status = null;
        if (string.IsNullOrEmpty(value)) return true;
        if (!Enum.TryParse<ServiceStatus>(value, true, out var parsed) || !Enum.IsDefined(parsed)) return false;

        status = parsed;
        return true;
    }

    /// <summary>Whether the request's <c>If-None-Match</c> matches the quoted entity tag.</summary>
    public static bool MatchesIfNoneMatch(HttpRequest request, string etag)
    {
        if (!EntityTagHeaderValue.TryParseList(request.Headers.IfNoneMatch.ToArray(), out var validators))
            return false;

        var current = new EntityTagHeaderValue(etag);
        return validators.Any(x => x.Equals(EntityTagHeaderValue.Any) || x.Compare(current, false));
    }

    private static ServiceRegistryBody V2Body(IEnumerable<ServiceInstanceListItem> items)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(items, JsonOptions);
        return new ServiceRegistryBody(body, ComputeETag(body));
    }

    private static ApiServiceInfoVM ToV1(ServiceInstanceListItem item)
    {
        return new ApiServiceInfoVM
        {
            ServiceId = item.ServiceId,
            ServiceName = item.ServiceName,
            Ip = item.Ip,
            Port = item.Port,
            MetaData = item.MetaData,
            Status = item.Status
        };
    }

    private static string ComputeETag(byte[] body)
    {
        return $"\"{Convert.ToHexString(SHA256.HashData(body))[..32]}\"";
    }

    private static string ComputeVersion(IEnumerable<ApiServiceInfoVM> services)
    {
        var plain = new StringBuilder();
        foreach (var service in services.OrderBy(x => x.ServiceId, StringComparer.Ordinal))
        {
            var metaData = service.MetaData == null
                ? ""
                : string.Join(",", service.MetaData.OrderBy(x => x, StringComparer.Ordinal));
            plain.Append(
                $"{service.ServiceId}&{service.ServiceName}&{service.Ip}&{service.Port}&{(int)service.Status}&{metaData}&");
        }

        return Encrypt.Md5(plain.ToString());
    }
}

/// <summary>
///     A service node's copy of the management node's service list, kept in memory by <see cref="NodeSyncClient" />.
///     The 1.x and v2 service list reads of the node's clients are answered from it, also while the management node
///     cannot be reached; until the first copy arrives they are forwarded.
/// </summary>
public sealed class ServiceRegistryReplica
{
    private ServiceRegistryList _current;

    public ServiceRegistryList Current => Volatile.Read(ref _current);

    /// <summary>Replaces the copy. Returns whether the version the clients compare (<see cref="ServiceRegistryList.Version" />) changed.</summary>
    public bool Swap(ServiceRegistryList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return Interlocked.Exchange(ref _current, list)?.Version != list.Version;
    }
}

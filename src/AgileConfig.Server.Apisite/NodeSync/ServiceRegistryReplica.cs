using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using AgileConfig.Server.Apisite.Controllers.api.Models;
using AgileConfig.Server.Common;
using AgileConfig.Server.Data.Entity;
using Microsoft.AspNetCore.Http;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     The service list as the 1.x registry API returns it, with its version: the MD5 that the management node
///     answers to heartbeats and that the client SDK computes from the list it fetched.
/// </summary>
public sealed class ServiceRegistryList
{
    /// <summary>Same JSON as the MVC controllers: camelCase names, enums as numbers, nulls written.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private const string ListPath = "/api/registercenter/services";

    private ServiceRegistryList(IReadOnlyList<ApiServiceInfoVM> services)
    {
        Services = services;
        Version = ComputeVersion(services);
        All = JsonSerializer.SerializeToUtf8Bytes(services, JsonOptions);
        Online = JsonSerializer.SerializeToUtf8Bytes(services.Where(x => x.Status == ServiceStatus.Healthy),
            JsonOptions);
        Offline = JsonSerializer.SerializeToUtf8Bytes(services.Where(x => x.Status == ServiceStatus.Unhealthy),
            JsonOptions);
    }

    public string Version { get; }
    public IReadOnlyList<ApiServiceInfoVM> Services { get; }

    /// <summary>Body of <c>GET /api/registercenter/services</c>.</summary>
    public byte[] All { get; }

    private byte[] Online { get; }
    private byte[] Offline { get; }

    public static ServiceRegistryList From(IEnumerable<ApiServiceInfoVM> services)
    {
        return new ServiceRegistryList(services.ToList());
    }

    /// <summary>
    ///     The body for a 1.x service list read (<c>GET /api/registercenter/services</c>, <c>/services/online</c>
    ///     or <c>/services/offline</c>); null for any other request.
    /// </summary>
    public byte[] BodyFor(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method)) return null;
        var path = request.Path.Value?.TrimEnd('/');
        if (string.Equals(path, ListPath, StringComparison.OrdinalIgnoreCase)) return All;
        if (string.Equals(path, ListPath + "/online", StringComparison.OrdinalIgnoreCase)) return Online;
        if (string.Equals(path, ListPath + "/offline", StringComparison.OrdinalIgnoreCase)) return Offline;
        return null;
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
///     The 1.x service list reads of the node's clients are answered from it, also while the management node
///     cannot be reached; until the first copy arrives they are forwarded.
/// </summary>
public sealed class ServiceRegistryReplica
{
    private ServiceRegistryList _current;

    public ServiceRegistryList Current => Volatile.Read(ref _current);

    /// <summary>Replaces the copy. Returns whether the version changed.</summary>
    public bool Swap(ServiceRegistryList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return Interlocked.Exchange(ref _current, list)?.Version != list.Version;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Controllers.Client;
using AgileConfig.Server.Apisite.Controllers.Client.v2;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     The service registry is kept in the management node's database, which service nodes do not have. A service
///     node answers the 1.x and v2 service list reads of its clients from its copy of the list
///     (<see cref="ServiceRegistryReplica" />), also while the management node cannot be reached, after checking the
///     application credentials against the snapshot, and forwards every
///     other registry request, and the list reads until the first copy arrives, to the management node (see
///     <see cref="RegistryForwarder" />), so its clients can use the registry like on every node of 1.13.4.
/// </summary>
public sealed class ServiceNodeRegistryMiddleware(
    RequestDelegate next,
    RegistryForwarder forwarder,
    ServiceRegistryReplica replica)
{
    public async Task InvokeAsync(HttpContext context, IAppBasicAuthService appBasicAuth,
        INodeSnapshotStore snapshotStore)
    {
        if (RegistryForwarder.IsRegistryRequest(context.Request))
        {
            var response = replica.Current?.ResponseFor(context.Request);
            // The list reads authenticate like on the management node; without a snapshot to check the
            // credentials against, the management node answers them.
            if (response != null && snapshotStore.Current != null)
            {
                if (!await appBasicAuth.ValidAsync(context.Request))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }

                if (response.ETag != null)
                {
                    context.Response.Headers.ETag = response.ETag;
                    if (ServiceRegistryList.MatchesIfNoneMatch(context.Request, response.ETag))
                    {
                        context.Response.StatusCode = StatusCodes.Status304NotModified;
                        return;
                    }
                }

                context.Response.ContentType = "application/json; charset=utf-8";
                context.Response.ContentLength = response.Body.Length;
                await context.Response.Body.WriteAsync(response.Body, context.RequestAborted);
                return;
            }

            await forwarder.ForwardAsync(context);
            return;
        }

        await next(context);
    }
}

/// <summary>
///     Limits a service node to the client read controllers; every other route returns 404.
/// </summary>
public sealed class ServiceNodeControllerFeatureProvider : IApplicationFeatureProvider<ControllerFeature>
{
    private static readonly HashSet<Type> Allowed =
        [typeof(ClientConfigController), typeof(PublishedConfigurationsController), typeof(ServiceInstancesController)];

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var controller in feature.Controllers.Where(x => !Allowed.Contains(x.AsType())).ToList())
            feature.Controllers.Remove(controller);
    }
}

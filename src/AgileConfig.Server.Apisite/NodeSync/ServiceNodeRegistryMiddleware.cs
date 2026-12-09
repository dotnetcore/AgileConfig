using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Controllers.api;
using AgileConfig.Server.Apisite.Controllers.api.v2;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace AgileConfig.Server.Apisite.NodeSync;

/// <summary>
///     The service registry is kept in the management node's database, which service nodes do not have. A service
///     node forwards every registry request to the management node (see <see cref="RegistryForwarder" />), so its
///     clients can use the registry like on every node of 1.13.4.
/// </summary>
public sealed class ServiceNodeRegistryMiddleware(RequestDelegate next, RegistryForwarder forwarder)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (RegistryForwarder.IsRegistryRequest(context.Request))
        {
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
        [typeof(ClientConfigController), typeof(PublishedConfigurationsController)];

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var controller in feature.Controllers.Where(x => !Allowed.Contains(x.AsType())).ToList())
            feature.Controllers.Remove(controller);
    }
}

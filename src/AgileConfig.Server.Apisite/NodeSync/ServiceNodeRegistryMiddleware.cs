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
///     node forwards the registry requests of service instances to the management node (see
///     <see cref="RegistryForwarder" />); other registry requests, or all of them when <c>node:registryForward</c> is
///     false, get an explicit error instead of a plain 404.
/// </summary>
public sealed class ServiceNodeRegistryMiddleware(RequestDelegate next, RegistryForwarder forwarder = null)
{
    /// <summary>Action of the websocket reply to an <c>s:</c> registry message that cannot be handled.</summary>
    public const string ErrorAction = "error";

    public const string UnavailableMessage = "The service registry is only available on the management node.";

    private static readonly string[] RegistryPaths = ["/api/registercenter", "/api/v2/service-instances"];

    public async Task InvokeAsync(HttpContext context)
    {
        if (RegistryPaths.Any(x => context.Request.Path.StartsWithSegments(x, StringComparison.OrdinalIgnoreCase)))
        {
            if (forwarder != null && RegistryForwarder.IsForwarded(context.Request))
            {
                await forwarder.ForwardAsync(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status501NotImplemented;
            await context.Response.WriteAsJsonAsync(new { message = UnavailableMessage }, context.RequestAborted);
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

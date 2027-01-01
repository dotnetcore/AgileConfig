using System;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Controllers.Client;
using AgileConfig.Server.Apisite.NodeSync;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace AgileConfig.Server.Apisite;

/// <summary>Runs after routing, before any middleware that can serve a response or upgrade a connection.</summary>
public sealed class PortIsolationMiddleware(RequestDelegate next, ListenerPorts ports)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (!ports.Enabled) return next(context);

        var path = context.Request.Path;
        var nodeSync = path.StartsWithSegments("/nodesync", StringComparison.OrdinalIgnoreCase);
        var controller = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        var controllerNamespace = controller?.ControllerTypeInfo.Namespace;
        var clientNamespace = typeof(ClientConfigController).Namespace;
        var clientRequest = path == "/ws" || nodeSync ||
                            path == "/health/live" || path == "/health/ready" ||
                            controllerNamespace == clientNamespace ||
                            controllerNamespace?.StartsWith(clientNamespace + ".", StringComparison.Ordinal) == true;

        // The legacy registry is forwarded before MVC on service nodes, so it has no controller endpoint there.
        if (ports.IsServiceNode)
            clientRequest |= RegistryForwarder.IsRegistryRequest(context.Request) || path == "/health/status";

        var localPort = context.Connection.LocalPort;
        var allowed = clientRequest ? ports.ServesClients(localPort) : ports.ServesAdmin(localPort);
        if (!allowed || (ports.IsServiceNode && nodeSync))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return next(context);
    }
}

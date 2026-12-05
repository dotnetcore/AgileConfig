using System;
using System.Globalization;
using System.Threading.Tasks;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite;

public sealed class DatabaseAvailabilityMiddleware(
    RequestDelegate next,
    InitializationState initialization,
    INodeSnapshotStore snapshotStore,
    ILogger<DatabaseAvailabilityMiddleware> logger)
{
    private static readonly TimeSpan StartupRetryAfter = TimeSpan.FromSeconds(2);

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/health/live")
        {
            await context.Response.WriteAsync("ok", context.RequestAborted);
            return;
        }

        if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/health/ready")
        {
            if (snapshotStore.IsReady)
                await context.Response.WriteAsync("ok", context.RequestAborted);
            else
                await Unavailable(context, "The node has no configuration snapshot yet.", StartupRetryAfter);
            return;
        }

        // Configuration clients are served from the snapshot and do not wait for the database.
        if (IsClientRead(context.Request))
        {
            if (!snapshotStore.IsReady)
            {
                await Unavailable(context, "The node has no configuration snapshot yet. Please retry later.",
                    StartupRetryAfter);
                return;
            }
        }
        else if (!initialization.IsReady)
        {
            await Unavailable(context, "The node is initializing its database. Please retry later.",
                StartupRetryAfter);
            return;
        }

        try
        {
            await next(context);
        }
        catch (DatabaseUnavailableException exception) when (!context.Response.HasStarted)
        {
            logger.LogWarning("Database unavailable for {Path}; returning HTTP 503.", context.Request.Path);
            await Unavailable(context, exception.Message, exception.RetryAfter);
        }
        catch (NodeSnapshotUnavailableException exception) when (!context.Response.HasStarted)
        {
            logger.LogWarning("Snapshot data unavailable for {Path}; returning HTTP 503.", context.Request.Path);
            await Unavailable(context, exception.Message, StartupRetryAfter);
        }
    }

    internal static bool IsClientRead(HttpRequest request)
    {
        var path = request.Path;
        if (path.Equals("/ws", StringComparison.OrdinalIgnoreCase)) return true;
        if (!HttpMethods.IsGet(request.Method)) return false;

        if (path.StartsWithSegments("/api/config/app", StringComparison.OrdinalIgnoreCase, out var appId))
            return appId.HasValue && appId.Value.Length > 1;

        return path.StartsWithSegments("/api/v2/applications", StringComparison.OrdinalIgnoreCase) &&
               path.Value.TrimEnd('/').EndsWith("/published-configurations", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task Unavailable(HttpContext context, string message, TimeSpan retryAfter)
    {
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            .ToString(CultureInfo.InvariantCulture);
        await context.Response.WriteAsJsonAsync(new { message }, context.RequestAborted);
    }
}

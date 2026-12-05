using System;
using System.Globalization;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Data.Abstraction;
using AgileConfig.Server.Data.Repository.Selector;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite;

/// <summary>
///     Health and status endpoints and the availability of client reads and management requests. On a service node
///     there is no <see cref="InitializationState" />: only snapshot reads are served there.
/// </summary>
public sealed class DatabaseAvailabilityMiddleware(
    RequestDelegate next,
    INodeSnapshotStore snapshotStore,
    ILogger<DatabaseAvailabilityMiddleware> logger,
    InitializationState initialization = null,
    NodeSyncStatus syncStatus = null,
    DatabaseCircuitRegistry circuits = null)
{
    private static readonly TimeSpan StartupRetryAfter = TimeSpan.FromSeconds(2);

    private const string StaleMessage =
        "The configuration snapshot of this node could not be confirmed with the management node for longer than node:snapshotMaxStaleSeconds. Please retry later.";

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/health/live")
        {
            await context.Response.WriteAsync("ok", context.RequestAborted);
            return;
        }

        if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/health/ready")
        {
            if (!snapshotStore.IsReady)
                await Unavailable(context, "The node has no configuration snapshot yet.", StartupRetryAfter);
            else if (syncStatus?.IsStale == true)
                await Unavailable(context, StaleMessage, StartupRetryAfter);
            else
                await context.Response.WriteAsync("ok", context.RequestAborted);
            return;
        }

        if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/health/status")
        {
            // Anonymous and read without touching the database, so the admin console can explain an outage.
            // Only states are reported: no provider, connection or error details.
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsJsonAsync(new
            {
                role = initialization == null ? "service" : "management",
                database = DatabaseState(),
                snapshotReady = snapshotStore.IsReady
            }, context.RequestAborted);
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

            if (syncStatus?.IsStale == true)
            {
                await Unavailable(context, StaleMessage, StartupRetryAfter);
                return;
            }
        }
        else if (initialization is { IsReady: false })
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

    /// <summary>
    ///     Null on a service node, which has no database.
    /// </summary>
    private string DatabaseState()
    {
        if (initialization == null) return null;
        if (!initialization.IsReady) return "initializing";
        return circuits?.IsAnyOpen == true ? "unavailable" : "available";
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

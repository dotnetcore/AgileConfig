using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.NodeSync;

public enum RegistryHeartbeatStatus
{
    /// <summary>The management node recorded the heartbeat.</summary>
    Received,

    /// <summary>The management node does not know the service instance.</summary>
    NotFound,

    /// <summary>The management node could not be reached or could not record the heartbeat.</summary>
    Failed
}

public sealed record RegistryHeartbeatResult(RegistryHeartbeatStatus Status, string ServicesVersion = null);

/// <summary>
///     Forwards the service registry requests of a service node's clients to the management node, which keeps the
///     registry in its database. Every request of the 1.x and v2 registry APIs is forwarded with its credentials, so
///     a service node serves the same registry API as every node of 1.13.4 did.
/// </summary>
public sealed class RegistryForwarder(
    NodeSyncOptions options,
    INodeSyncTransport transport,
    ILogger<RegistryForwarder> logger)
{
    public const string UpstreamUnavailableMessage =
        "The service registry of the management node cannot be reached. Please retry later.";

    private const string HeartbeatPath = "api/registercenter/heartbeat";
    private const string ForwardedForHeader = "X-Forwarded-For";

    /// <summary>How long a forwarded request may take before the management node counts as unreachable.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(2);

    private static readonly HashSet<string> SkippedRequestHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host", "Connection", "Keep-Alive", "Proxy-Connection", "Proxy-Authorization", "TE", "Trailer",
        "Transfer-Encoding", "Upgrade", "Expect", ForwardedForHeader, NodeSyncOptions.TokenHeader
    };

    private static readonly HashSet<string> SkippedResponseHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection", "Keep-Alive", "Transfer-Encoding", "Trailer", "Upgrade"
    };

    private static readonly string[] RegistryPaths = ["/api/registercenter", "/api/v2/service-instances"];

    /// <summary>Whether the request belongs to the 1.x or v2 service registry API.</summary>
    public static bool IsRegistryRequest(HttpRequest request)
    {
        return RegistryPaths.Any(x => request.Path.StartsWithSegments(x, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Sends the request to the management node and copies its response. Answers 503 when the management node
    ///     cannot be reached.
    /// </summary>
    public async Task ForwardAsync(HttpContext context)
    {
        var request = context.Request;
        using var message = new HttpRequestMessage(new HttpMethod(request.Method),
            new Uri(options.Upstream, request.Path.ToUriComponent().TrimStart('/') + request.QueryString));
        if (request.ContentLength > 0 || request.Headers.ContainsKey("Transfer-Encoding"))
            message.Content = new StreamContent(request.Body);

        foreach (var (name, values) in request.Headers)
        {
            if (SkippedRequestHeaders.Contains(name)) continue;
            if (!message.Headers.TryAddWithoutValidation(name, values.ToArray()))
                message.Content?.Headers.TryAddWithoutValidation(name, values.ToArray());
        }

        var forwardedFor = request.Headers[ForwardedForHeader]
            .Append(context.Connection.RemoteIpAddress?.ToString())
            .Where(x => !string.IsNullOrEmpty(x))
            .ToList();
        if (forwardedFor.Count > 0)
            message.Headers.TryAddWithoutValidation(ForwardedForHeader, string.Join(", ", forwardedFor));

        HttpResponseMessage response;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted))
        {
            timeout.CancelAfter(Timeout);
            try
            {
                response = await transport.SendAsync(message, timeout.Token);
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException &&
                                              !context.RequestAborted.IsCancellationRequested)
            {
                logger.LogWarning(
                    "Registry request {Method} {Path} could not be forwarded to the management node: {Error}",
                    request.Method, request.Path, exception.Message);
                await UnavailableAsync(context);
                return;
            }
        }

        using (response)
        {
            context.Response.StatusCode = (int)response.StatusCode;
            foreach (var (name, values) in response.Headers.Concat(response.Content.Headers))
                if (!SkippedResponseHeaders.Contains(name))
                    context.Response.Headers[name] = values.ToArray();
            if (response.Headers.Location is { IsAbsoluteUri: true } location)
                context.Response.Headers.Location = LocalLocation(request, location);
            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
    }

    /// <summary>
    ///     A location the management node built from its own address points to the same resource on this node.
    /// </summary>
    private string LocalLocation(HttpRequest request, Uri location)
    {
        var upstream = options.Upstream.AbsoluteUri;
        var value = location.AbsoluteUri;
        if (!value.StartsWith(upstream, StringComparison.OrdinalIgnoreCase)) return value;
        return $"{request.Scheme}://{request.Host.ToUriComponent()}{request.PathBase.ToUriComponent()}/" +
               value[upstream.Length..];
    }

    /// <summary>
    ///     Records a heartbeat of a service instance on the management node, for an <c>s:ping:</c> message of a
    ///     client connected to this node. The heartbeat is sent with the application credentials the client
    ///     connected with. Returns the version of the service list on success.
    /// </summary>
    public async Task<RegistryHeartbeatResult> HeartbeatAsync(string uniqueId, string authorization,
        CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(options.Upstream, HeartbeatPath))
        {
            Content = JsonContent.Create(new { uniqueId })
        };
        if (!string.IsNullOrEmpty(authorization))
            message.Headers.TryAddWithoutValidation("Authorization", authorization);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await transport.SendAsync(message, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new RegistryHeartbeatResult(RegistryHeartbeatStatus.NotFound);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("The management node answered the heartbeat of service {ServiceId} with {Status}.",
                    uniqueId, (int)response.StatusCode);
                return new RegistryHeartbeatResult(RegistryHeartbeatStatus.Failed);
            }

            var result = await response.Content.ReadFromJsonAsync<WebsocketAction>(timeout.Token);
            return new RegistryHeartbeatResult(RegistryHeartbeatStatus.Received, result?.Data);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException
                                              or JsonException &&
                                          !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The heartbeat of service {ServiceId} could not be forwarded to the management node: {Error}",
                uniqueId, exception.Message);
            return new RegistryHeartbeatResult(RegistryHeartbeatStatus.Failed);
        }
    }

    private static async Task UnavailableAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = ((int)RetryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        await context.Response.WriteAsJsonAsync(new { message = UpstreamUnavailableMessage }, context.RequestAborted);
    }
}

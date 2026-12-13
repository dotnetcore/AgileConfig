using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AgileConfig.Server.Application;
using AgileConfig.Server.Apisite.Controllers.api.v2;
using AgileConfig.Server.Apisite.Controllers.api.v2.Models;
using AgileConfig.Server.Apisite.Filters;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.Data.Entity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AgileConfig.Server.Apisite.Controllers.Client.v2;

/// <summary>
///     Version 2 of the 1.x registry API for clients (<c>/api/registercenter</c>), with resource URLs, HTTP methods
///     and status codes. The representations keep the 1.x field names, so the client SDK can reuse its models. Like
///     the 1.x registry API and the published configuration read, it authenticates with the appId and secret of an
///     application (HTTP Basic).
/// </summary>
[ApiController]
[Route("api/v2/service-instances")]
// Ordered before the [ApiController] model validation filter, so anonymous requests never get a 400.
[TypeFilter(typeof(AppBasicAuthenticationAttribute), Order = int.MinValue)]
public sealed class ServiceInstancesController : ControllerBase
{
    private readonly IServiceInstanceManagementService _serviceInstanceManagementService;

    public ServiceInstancesController(
        IServiceInstanceManagementService serviceInstanceManagementService)
    {
        _serviceInstanceManagementService = serviceInstanceManagementService;
    }

    /// <summary>
    ///     The service list, optionally only the instances with the given status (<c>healthy</c> or
    ///     <c>unhealthy</c>). The ETag changes with the list; send it in <c>If-None-Match</c> to get 304 while the
    ///     list is unchanged. Service nodes answer it from their copy of the list, also while the management node is
    ///     unreachable.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ServiceInstanceListItem>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    public async Task<IActionResult> GetAll([FromQuery] string status)
    {
        if (!ServiceRegistryList.TryParseStatus(status, out var filter))
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unknown service status.",
                detail: $"The status '{status}' is not one of healthy or unhealthy.");

        var instances = await _serviceInstanceManagementService.GetAllAsync();
        // Built like a service node's copy, so every node returns the same bytes and ETag.
        var list = ServiceRegistryList.From(instances.Select(x => x.ToV2ListItem())).V2List(filter);
        Response.Headers.ETag = list.ETag;
        if (ServiceRegistryList.MatchesIfNoneMatch(Request, list.ETag))
            return StatusCode(StatusCodes.Status304NotModified);

        return File(list.Body, "application/json; charset=utf-8");
    }

    [HttpGet("{serviceInstanceId}", Name = RouteNames.ServiceInstance)]
    public async Task<ActionResult<ServiceInstanceResource>> GetById(string serviceInstanceId)
    {
        var result = await _serviceInstanceManagementService.GetByIdAsync(serviceInstanceId);
        return result.Succeeded ? Ok(result.Value.ToV2Resource()) : NotFound();
    }

    /// <summary>
    ///     Registers an instance, or refreshes the instance registered with the same <c>serviceId</c>: 201 with its
    ///     location when it is new, 200 when it existed.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ServiceInstanceResource), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ServiceInstanceResource), StatusCodes.Status200OK)]
    public async Task<ActionResult<ServiceInstanceResource>> Register(RegisterServiceInstanceRequest request)
    {
        var result = await _serviceInstanceManagementService.RegisterAsync(new RegisterServiceInstanceCommand(
            request.ServiceId,
            request.ServiceName,
            request.Ip,
            request.Port,
            JsonSerializer.Serialize(request.MetaData ?? []),
            request.CheckUrl,
            request.AlarmUrl,
            request.HeartBeatMode,
            RegisterWay.Auto,
            RejectExisting: false));
        if (!result.Succeeded) return MapFailure(result.Error, "Service instance registration failed.");

        var resource = result.Value.Instance.ToV2Resource();
        if (result.Value.WasExisting) return Ok(resource);

        return CreatedAtRoute(RouteNames.ServiceInstance,
            new { serviceInstanceId = result.Value.UniqueId }, resource);
    }

    [HttpDelete("{serviceInstanceId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unregister(string serviceInstanceId)
    {
        var result = await _serviceInstanceManagementService.UnregisterAsync(serviceInstanceId);
        return result.Succeeded ? NoContent() : MapFailure(result.Error, "Service instance could not be unregistered.");
    }

    /// <summary>
    ///     Records a heartbeat. The reply carries the version of the service list, which changes when the list does;
    ///     404 means the instance is not registered (any more).
    /// </summary>
    [HttpPut("{serviceInstanceId}/heartbeat")]
    public async Task<ActionResult<HeartbeatResource>> Heartbeat(string serviceInstanceId)
    {
        var result = await _serviceInstanceManagementService.ReceiveHeartbeatAsync(serviceInstanceId);
        if (!result.Succeeded) return NotFound();

        return Ok(new HeartbeatResource
        {
            Id = result.Value.ServiceInstanceId,
            ReceivedAt = result.Value.ReceivedAt,
            ServicesVersion = result.Value.ServicesVersion
        });
    }

    private ObjectResult MapFailure(ApplicationError error, string title)
    {
        return error switch
        {
            ApplicationError.NotFound => Problem(statusCode: 404, title: "Service instance not found."),
            ApplicationError.Conflict => Problem(statusCode: 409, title: "Service instance conflict."),
            ApplicationError.ValidationFailed => Problem(statusCode: 400, title: "Invalid service instance request."),
            ApplicationError.Forbidden => Problem(statusCode: 403, title: "Service instance operation forbidden."),
            _ => Problem(statusCode: 500, title: title)
        };
    }
}

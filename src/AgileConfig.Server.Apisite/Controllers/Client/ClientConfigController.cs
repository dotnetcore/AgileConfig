using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Controllers.api.Models;
using AgileConfig.Server.Apisite.Filters;
using AgileConfig.Server.Apisite.Metrics;
using AgileConfig.Server.Apisite.Models;
using AgileConfig.Server.Apisite.Models.Mapping;
using AgileConfig.Server.Common;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AgileConfig.Server.Apisite.Controllers.Client;

/// <summary>
///     Client-facing configuration read served from the node snapshot. It is available on both the
///     management node and service nodes, so it must not depend on the database. Like every controller in
///     this namespace it serves the client SDK and authenticates with the application's appId and secret.
/// </summary>
[Route("api/config")]
public class ClientConfigController : Controller
{
    private readonly IMeterService _meterService;
    private readonly INodeSnapshotStore _snapshotStore;

    public ClientConfigController(INodeSnapshotStore snapshotStore, IMeterService meterService)
    {
        _snapshotStore = snapshotStore;
        _meterService = meterService;
    }

    /// <summary>
    ///     Retrieve all published configuration items for an application, including inherited entries.
    ///     Note: this endpoint authenticates with appId and secret instead of username and password.
    /// </summary>
    /// <param name="appId">Application ID.</param>
    /// <param name="env">Target environment.</param>
    /// <returns></returns>
    [TypeFilter(typeof(AppBasicAuthenticationAttribute))]
    [HttpGet("app/{appId}")]
    public async Task<ActionResult<List<ApiConfigVM>>> GetAppConfig(string appId, [FromQuery] EnvString env)
    {
        ArgumentException.ThrowIfNullOrEmpty(appId);

        var idInHeader = Encrypt.UnboxBasicAuth(HttpContext.Request).Item1;

        if (appId != idInHeader)
        {
            await Response.WriteAsync("The AppId does not match the ID in Basic Authentication.");
            return BadRequest();
        }

        // Served from the node's snapshot, so it keeps working while the database or upstream is unavailable.
        var snapshot = _snapshotStore.GetRequired();
        if (snapshot.GetApp(appId) == null) return NotFound();

        var entry = snapshot.GetEntry(appId, env.Value);
        // A configured environment without an entry means its data could not be loaded, not that it is empty.
        if (entry == null && snapshot.ResolveEnvironment(env.Value) != null)
            throw new NodeSnapshotUnavailableException(
                $"Published configuration of environment '{env.Value}' is not available on this node yet.");

        Response?.Headers?.Append("publish-time-line-id", entry?.PublishTimelineId ?? "");

        _meterService.PullAppConfigCounter?.Add(1, new KeyValuePair<string, object>("appId", appId),
            new KeyValuePair<string, object>("env", env));

        return (entry?.Configs ?? []).Select(x => new Config
        {
            Id = x.Id,
            Group = x.Group,
            Key = x.Key,
            Value = x.Value
        }.ToApiConfigVM()).ToList();
    }
}

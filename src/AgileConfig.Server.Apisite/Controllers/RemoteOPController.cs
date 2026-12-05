using System;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.IService;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.Controllers;

/// <summary>
///     Receives commands sent from other nodes.
/// </summary>
public class RemoteOpController : Controller
{
    private readonly IConfigService _configService;
    private readonly ILogger _logger;
    private readonly IServiceInfoService _serviceInfoService;
    private readonly IWebsocketCollection _websocketCollection;

    public RemoteOpController(IConfigService configService,
        IServiceInfoService serviceInfoService,
        IWebsocketCollection websocketCollection,
        ILoggerFactory loggerFactory)
    {
        _serviceInfoService = serviceInfoService;
        _configService = configService;
        _websocketCollection = websocketCollection;
        _logger = loggerFactory.CreateLogger<RemoteServerProxyController>();
    }

    [HttpPost]
    public IActionResult AllClientsDoActionAsync([FromBody] WebsocketAction action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        _websocketCollection.SendActionToAll(action);

        return Json(new
        {
            success = true
        });
    }

    [HttpPost]
    public IActionResult AppClientsDoActionAsync([FromQuery] string appId, [FromQuery] string env,
        [FromBody] WebsocketAction action)
    {
        if (string.IsNullOrEmpty(appId)) throw new ArgumentNullException(nameof(appId));
        if (action == null) throw new ArgumentNullException(nameof(action));
        if (string.IsNullOrEmpty(env)) throw new ArgumentNullException(nameof(env));

        _websocketCollection.SendActionToAppClients(appId, env, action);

        return Json(new
        {
            success = true
        });
    }

    [HttpPost]
    public async Task<IActionResult> OneClientDoActionAsync([FromQuery] string clientId,
        [FromBody] WebsocketAction action)
    {
        var client = _websocketCollection.Get(clientId);
        if (client == null) throw new Exception($"Can not find websocket client by id: {clientId}");
        if (action == null) throw new ArgumentNullException(nameof(action));

        await _websocketCollection.SendActionToOne(client, action);

        return Json(new
        {
            success = true
        });
    }

    [HttpPost]
    public IActionResult ClearConfigServiceCache()
    {
        _configService.ClearCache();

        _logger.LogInformation("Server clear all config's cache .");

        return Json(new
        {
            success = true
        });
    }

    [HttpPost]
    public IActionResult ClearServiceInfoCache()
    {
        _serviceInfoService.ClearCache();

        _logger.LogInformation("Server clear all serviceInfo's cache .");

        return Json(new
        {
            success = true
        });
    }

    [HttpPost]
    public IActionResult RegisterNode()
    {
        return Content("ok");
    }
}
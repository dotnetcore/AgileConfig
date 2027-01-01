using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Websocket;
using AgileConfig.Server.Application;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.IService;
using Microsoft.AspNetCore.Mvc;

namespace AgileConfig.Server.Apisite.Controllers;

/// <summary>
///     Reports node status information, such as connected clients.
/// </summary>
public class ReportController : Controller
{
    private readonly IAppService _appService;
    private readonly IConfigService _configService;
    private readonly INodeDirectory _nodeDirectory;
    private readonly IServiceInfoService _serviceInfoService;
    private readonly IWebsocketCollection _websocketCollection;

    public ReportController(
        IConfigService configService,
        IAppService appService,
        INodeDirectory nodeDirectory,
        IServiceInfoService serviceInfoService,
        IWebsocketCollection websocketCollection)
    {
        _appService = appService;
        _configService = configService;
        _nodeDirectory = nodeDirectory;
        _serviceInfoService = serviceInfoService;
        _websocketCollection = websocketCollection;
    }

    /// <summary>
    ///     Get client connections on the current node.
    /// </summary>
    /// <returns></returns>
    public IActionResult Clients()
    {
        var report = _websocketCollection.Report();

        return Json(report);
    }

    /// <summary>
    ///     Search the clients connected to one node, or to every node when <paramref name="nodeId" /> is empty.
    ///     Nodes that cannot be asked are skipped.
    /// </summary>
    public async Task<IActionResult> SearchServerNodeClients(string nodeId, string appId, string env, int current,
        int pageSize)
    {
        if (current <= 0) throw new ArgumentException("current can not less than 1 .");
        if (pageSize <= 0) throw new ArgumentException("pageSize can not less than 1 .");

        var nodeIds = string.IsNullOrEmpty(nodeId)
            ? _nodeDirectory.GetNodes().Select(x => x.Id).ToList()
            : [nodeId];
        var reports = await Task.WhenAll(nodeIds.Select(id =>
            _nodeDirectory.GetClientsAsync(id, HttpContext.RequestAborted)));
        var clients = reports.Where(x => x.Succeeded).SelectMany(x => x.Value).ToList();

        // filter by env
        if (!string.IsNullOrEmpty(env))
            clients = clients.Where(x => x.Env?.Contains(env, StringComparison.CurrentCultureIgnoreCase) == true)
                .ToList();
        // filter by appid
        if (!string.IsNullOrEmpty(appId))
            clients = clients
                .Where(x => x.AppId?.Contains(appId, StringComparison.CurrentCultureIgnoreCase) == true).ToList();

        var page = clients.OrderBy(i => i.Address).ThenBy(i => i.Id).Skip((current - 1) * pageSize).Take(pageSize);

        return Json(new
        {
            current,
            pageSize,
            success = true,
            total = clients.Count,
            data = page
        });
    }

    /// <summary>
    ///     Get the number of enabled applications.
    /// </summary>
    /// <returns></returns>
    public async Task<IActionResult> AppCount()
    {
        var appCount = await _appService.CountEnabledAppsAsync();
        return Json(appCount);
    }

    /// <summary>
    ///     Get the number of enabled configuration items.
    /// </summary>
    /// <returns></returns>
    public async Task<IActionResult> ConfigCount()
    {
        var configCount = await _configService.CountEnabledConfigsAsync();
        return Json(configCount);
    }

    /// <summary>
    ///     Get the number of nodes: the management node and the connected service nodes.
    /// </summary>
    /// <returns></returns>
    public IActionResult NodeCount()
    {
        return Json(_nodeDirectory.GetNodes().Count);
    }

    /// <summary>
    ///     Get the management node and the connected service nodes with their client counts.
    /// </summary>
    /// <returns></returns>
    public IActionResult RemoteNodesStatus()
    {
        return Json(_nodeDirectory.GetNodes());
    }

    public async Task<IActionResult> ServiceCount()
    {
        var services = await _serviceInfoService.GetAllServiceInfoAsync();
        var serviceCount = services.Count;
        var serviceOnCount = services.Count(x => x.Status == ServiceStatus.Healthy);
        return Json(new
        {
            serviceCount,
            serviceOnCount
        });
    }
}
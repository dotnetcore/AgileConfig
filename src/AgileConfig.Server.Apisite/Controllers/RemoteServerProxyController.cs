using System.Linq;
using System.Threading.Tasks;
using Agile.Config.Protocol;
using AgileConfig.Server.Apisite.Utilites;
using AgileConfig.Server.Application;
using AgileConfig.Server.Common.EventBus;
using AgileConfig.Server.Common.Resources;
using AgileConfig.Server.Event;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite.Controllers;

/// <summary>
///     Handles console requests for actions on the clients of a node. Service nodes are reached over their node
///     channel; the management node's own clients are handled in process.
/// </summary>
[Authorize]
public class RemoteServerProxyController : Controller
{
    private readonly ILogger _logger;
    private readonly INodeDirectory _nodeDirectory;
    private readonly ITinyEventBus _tinyEventBus;

    public RemoteServerProxyController(
        INodeDirectory nodeDirectory,
        ILoggerFactory loggerFactory,
        ITinyEventBus tinyEventBus
    )
    {
        _nodeDirectory = nodeDirectory;
        _tinyEventBus = tinyEventBus;
        _logger = loggerFactory.CreateLogger<RemoteServerProxyController>();
    }

    /// <summary>
    ///     Tell a client of a node to go offline.
    /// </summary>
    /// <param name="nodeId">Id of the node the client is connected to.</param>
    /// <param name="clientId">Client identifier to disconnect.</param>
    /// <returns>Operation result.</returns>
    [HttpPost]
    public async Task<IActionResult> Client_Offline(string nodeId, string clientId)
    {
        if (Appsettings.IsPreviewMode)
            return Json(new
            {
                success = false,
                message = Messages.DemoModeNoClientDisconnect
            });

        if (string.IsNullOrEmpty(clientId)) return Result(NodeOperationError.ClientNotFound);

        var action = new WebsocketAction { Action = ActionConst.Offline, Module = ActionModule.ConfigCenter };
        var result = await _nodeDirectory.SendActionAsync(nodeId, NodeClientTarget.Client(clientId), action,
            HttpContext.RequestAborted);
        if (result.Succeeded) _tinyEventBus.Fire(new DiscoinnectSuccessful(clientId, this.GetCurrentUserName()));

        _logger.LogInformation("Client {ClientId} on node {NodeId} told to go offline: {Result}.", clientId, nodeId,
            result.Error);

        return Result(result.Error);
    }

    /// <summary>
    ///     Tell all clients of a node, or of every node when <paramref name="nodeId" /> is empty, to reload their
    ///     configuration.
    /// </summary>
    /// <param name="nodeId">Node id; empty for every node.</param>
    /// <returns>Operation result; fails when any node fails.</returns>
    [HttpPost]
    public async Task<IActionResult> AllClients_Reload(string nodeId)
    {
        var nodeIds = string.IsNullOrEmpty(nodeId)
            ? _nodeDirectory.GetNodes().Select(x => x.Id).ToList()
            : [nodeId];
        var action = new WebsocketAction { Action = ActionConst.Reload, Module = ActionModule.ConfigCenter };
        var results = await Task.WhenAll(nodeIds.Select(async id =>
        {
            var result = await _nodeDirectory.SendActionAsync(id, NodeClientTarget.All, action,
                HttpContext.RequestAborted);
            _logger.LogInformation("Clients on node {NodeId} told to reload: {Result}.", id, result.Error);
            return result;
        }));

        return Result(results.Select(x => x.Error).FirstOrDefault(x => x != NodeOperationError.None));
    }

    /// <summary>
    ///     Tell a client of a node to reload its configuration.
    /// </summary>
    /// <param name="nodeId">Id of the node the client is connected to.</param>
    /// <param name="clientId">Client identifier to reload.</param>
    /// <returns>Operation result.</returns>
    [HttpPost]
    public async Task<IActionResult> Client_Reload(string nodeId, string clientId)
    {
        if (string.IsNullOrEmpty(clientId)) return Result(NodeOperationError.ClientNotFound);

        var action = new WebsocketAction { Action = ActionConst.Reload, Module = ActionModule.ConfigCenter };
        var result = await _nodeDirectory.SendActionAsync(nodeId, NodeClientTarget.Client(clientId), action,
            HttpContext.RequestAborted);

        _logger.LogInformation("Client {ClientId} on node {NodeId} told to reload: {Result}.", clientId, nodeId,
            result.Error);

        return Result(result.Error);
    }

    private IActionResult Result(NodeOperationError error)
    {
        if (error == NodeOperationError.None) return Json(new { success = true });

        return Json(new
        {
            success = false,
            message = error switch
            {
                NodeOperationError.NodeNotFound => Messages.NodeNotFound,
                NodeOperationError.ClientNotFound => Messages.ClientNotFound,
                NodeOperationError.NodeUnavailable => Messages.NodeUnavailable,
                NodeOperationError.TimedOut => Messages.NodeRequestTimedOut,
                _ => Messages.NodeOperationFailed
            }
        });
    }
}
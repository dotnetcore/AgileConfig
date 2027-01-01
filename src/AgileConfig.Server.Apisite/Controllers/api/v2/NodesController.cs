using System.Collections.Generic;
using System.Linq;
using AgileConfig.Server.Application;
using AgileConfig.Server.Apisite.Controllers.api.v2.Models;
using AgileConfig.Server.Apisite.Filters;
using AgileConfig.Server.IService;
using Microsoft.AspNetCore.Mvc;

namespace AgileConfig.Server.Apisite.Controllers.api.v2;

/// <summary>
///     Version 2 node resources: the management node and the service nodes connected to it. Read only.
/// </summary>
[ApiController]
[Route("api/v2/nodes")]
[TypeFilter(typeof(AdmBasicAuthenticationAttribute))]
public sealed class NodesController : ControllerBase
{
    private readonly INodeDirectory _nodeDirectory;

    public NodesController(INodeDirectory nodeDirectory)
    {
        _nodeDirectory = nodeDirectory;
    }

    [HttpGet]
    [TypeFilter(typeof(PermissionCheckByBasicAttribute), Arguments = new object[] { Functions.Node_Read })]
    public ActionResult<IReadOnlyList<NodeResource>> GetAll()
    {
        return Ok(_nodeDirectory.GetNodes().Select(x => x.ToV2Resource()).ToList());
    }

    [HttpGet("{nodeId}", Name = RouteNames.Node)]
    [TypeFilter(typeof(PermissionCheckByBasicAttribute), Arguments = new object[] { Functions.Node_Read })]
    public ActionResult<NodeResource> GetById(string nodeId)
    {
        var node = _nodeDirectory.GetNode(nodeId);
        return node == null ? NotFound() : Ok(node.ToV2Resource());
    }
}
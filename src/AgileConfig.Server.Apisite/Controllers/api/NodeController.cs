using System.Collections.Generic;
using System.Linq;
using AgileConfig.Server.Application;
using AgileConfig.Server.Apisite.Controllers.api.Models;
using AgileConfig.Server.Apisite.Filters;
using AgileConfig.Server.Apisite.Models.Mapping;
using Microsoft.AspNetCore.Mvc;

namespace AgileConfig.Server.Apisite.Controllers.api;

/// <summary>
///     Node API: the management node and the service nodes connected to it. Read only.
/// </summary>
[TypeFilter(typeof(AdmBasicAuthenticationAttribute))]
[Route("api/[controller]")]
public class NodeController : Controller
{
    private readonly INodeDirectory _nodeDirectory;

    public NodeController(INodeDirectory nodeDirectory)
    {
        _nodeDirectory = nodeDirectory;
    }

    /// <summary>
    ///     Get all nodes.
    /// </summary>
    /// <returns></returns>
    [HttpGet]
    public ActionResult<IEnumerable<ApiNodeVM>> GetAll()
    {
        var vms = _nodeDirectory.GetNodes().Select(x => x.ToApiNodeVM());

        return Json(vms);
    }
}
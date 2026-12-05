using AgileConfig.Server.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AgileConfig.Server.Apisite.Controllers;

/// <summary>
///     The management node and the service nodes connected to it. Read only: a service node appears while it is
///     connected to the node channel.
/// </summary>
[Authorize]
public class ServerNodeController : Controller
{
    private readonly INodeDirectory _nodeDirectory;

    public ServerNodeController(INodeDirectory nodeDirectory)
    {
        _nodeDirectory = nodeDirectory;
    }

    [HttpGet]
    public IActionResult All()
    {
        return Json(new
        {
            success = true,
            data = _nodeDirectory.GetNodes()
        });
    }
}
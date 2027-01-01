using System;
using System.Linq;
using System.Threading.Tasks;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace AgileConfig.Server.Apisite.Controllers.api.v2;

public sealed class V2EnvironmentFilterAttribute : IAsyncActionFilter
{
    private readonly INodeSnapshotStore _snapshotStore;

    public V2EnvironmentFilterAttribute(INodeSnapshotStore snapshotStore)
    {
        _snapshotStore = snapshotStore;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        context.ActionArguments.TryGetValue("environment", out var value);
        var environment = value as string;
        // The snapshot carries the environment list, so client requests are validated without the database.
        // Only the management node can fall back to the settings, because service nodes have no database.
        var environments = _snapshotStore.Current?.Environments ??
                           await context.HttpContext.RequestServices.GetRequiredService<ISettingService>()
                               .GetEnvironmentList();
        var configuredEnvironment = environments
            .FirstOrDefault(x => string.Equals(x, environment, StringComparison.OrdinalIgnoreCase));

        if (configuredEnvironment == null)
        {
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Unknown environment.",
                Detail = $"The environment '{environment}' is not configured."
            };
            var result = new ObjectResult(problem) { StatusCode = problem.Status };
            result.ContentTypes.Add("application/problem+json");
            context.Result = result;
            return;
        }

        context.ActionArguments["environment"] = configuredEnvironment;
        await next();
    }
}

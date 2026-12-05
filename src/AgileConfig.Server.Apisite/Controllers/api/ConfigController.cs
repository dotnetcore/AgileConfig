using AgileConfig.Server.Apisite.Controllers.api.Models;
using AgileConfig.Server.Apisite.Filters;
using AgileConfig.Server.Apisite.Metrics;
using AgileConfig.Server.Apisite.Models;
using AgileConfig.Server.Apisite.Models.Mapping;
using AgileConfig.Server.Application;
using AgileConfig.Server.Application.Configurations;
using AgileConfig.Server.Common;
using AgileConfig.Server.Common.Resources;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace AgileConfig.Server.Apisite.Controllers.api;

[Route("api/[controller]")]
public class ConfigController : Controller
{
    private readonly IAppService _appService;
    private readonly IConfigurationManagementService _configurationManagementService;
    private readonly IConfigService _configService;
    private readonly IMeterService _meterService;
    private readonly INodeSnapshotStore _snapshotStore;

    public ConfigController(
        IConfigService configService,
        IAppService appService,
        INodeSnapshotStore snapshotStore,
        IMeterService meterService,
        IConfigurationManagementService configurationManagementService
    )
    {
        _configService = configService;
        _appService = appService;
        _snapshotStore = snapshotStore;
        _meterService = meterService;
        _configurationManagementService = configurationManagementService;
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

        // Served from the node's snapshot, so it keeps working while the database is unavailable.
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

    /// <summary>
    ///     Retrieve configuration items for an application, which may include unpublished items.
    /// </summary>
    /// <param name="appId">Application ID.</param>
    /// <param name="env">Target environment.</param>
    /// <returns></returns>
    [TypeFilter(typeof(AdmBasicAuthenticationAttribute))]
    [HttpGet]
    [TypeFilter(typeof(PermissionCheckByBasicAttribute),
        Arguments = new object[] { Functions.Config_Read, AppScope.App })]
    public async Task<ActionResult<List<ApiConfigVM>>> GetConfigs(string appId, EnvString env)
    {
        ArgumentException.ThrowIfNullOrEmpty(appId);

        var configs = await _configService.GetByAppIdAsync(appId, env.Value);

        return configs.Select(x => x.ToApiConfigVM()).ToList();
    }

    /// <summary>
    ///     Get configuration details by identifier.
    /// </summary>
    /// <param name="id">Configuration identifier.</param>
    /// <param name="env">Target environment.</param>
    /// <returns></returns>
    [TypeFilter(typeof(AdmBasicAuthenticationAttribute))]
    [HttpGet("{id}")]
    [TypeFilter(typeof(PermissionCheckByBasicAttribute),
        Arguments = new object[] { Functions.Config_Read, AppScope.Config })]
    public async Task<ActionResult<ApiConfigVM>> GetConfig(string id, EnvString env)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        var config = await _configService.GetAsync(id, env.Value);
        if (config == null || config.Status == ConfigStatus.Deleted) return NotFound();

        return config.ToApiConfigVM();
    }

    /// <summary>
    ///     Create a configuration item.
    /// </summary>
    /// <param name="model">Configuration payload.</param>
    /// <param name="env">Target environment.</param>
    /// <returns></returns>
    [ProducesResponseType(201)]
    [TypeFilter(typeof(AdmBasicAuthenticationAttribute))]
    [TypeFilter(typeof(PermissionCheckByBasicAttribute),
        Arguments = new object[] { Functions.Config_Add, AppScope.App })]
    [HttpPost]
    public async Task<IActionResult> Add([FromBody] ApiConfigVM model, EnvString env)
    {
        var requiredResult = CheckRequired(model);

        if (!requiredResult.Item1)
        {
            Response.StatusCode = 400;
            return Json(new
            {
                message = requiredResult.Item2
            });
        }

        var config = model.ToConfigVM();
        var result = await _configurationManagementService.CreateAsync(new CreateConfigurationCommand(
            config.Id,
            config.AppId,
            config.Group,
            config.Key,
            config.Value,
            config.Description,
            env.Value));

        if (result.Succeeded) return Created("/api/config/" + result.Value.Id, "");

        Response.StatusCode = 400;
        return Json(new
        {
            message = GetCreateErrorMessage(result.Error, config.AppId)
        });
    }

    /// <summary>
    ///     Edit a configuration item.
    /// </summary>
    /// <param name="id">Configuration identifier.</param>
    /// <param name="model">Configuration payload.</param>
    /// <param name="env">Target environment.</param>
    /// <returns></returns>
    [TypeFilter(typeof(AdmBasicAuthenticationAttribute))]
    [TypeFilter(typeof(PermissionCheckByBasicAttribute),
        Arguments = new object[] { Functions.Config_Edit, AppScope.Config })]
    [HttpPut("{id}")]
    public async Task<IActionResult> Edit(string id, [FromBody] ApiConfigVM model, EnvString env)
    {
        var requiredResult = CheckRequired(model);

        if (!requiredResult.Item1)
        {
            Response.StatusCode = 400;
            return Json(new
            {
                message = requiredResult.Item2
            });
        }

        model.Id = id;
        var config = model.ToConfigVM();
        var result = await _configurationManagementService.UpdateAsync(new UpdateConfigurationCommand(
            config.Id,
            config.AppId,
            config.Group,
            config.Key,
            config.Value,
            config.Description,
            env.Value));
        if (result.Succeeded) return Ok();

        Response.StatusCode = 400;
        return Json(new
        {
            message = await GetUpdateErrorMessage(result.Error, config.AppId, id, env.Value)
        });
    }

    /// <summary>
    ///     Delete a configuration item.
    /// </summary>
    /// <param name="id">Configuration identifier.</param>
    /// <param name="env">Target environment.</param>
    /// <returns></returns>
    [ProducesResponseType(204)]
    [TypeFilter(typeof(AdmBasicAuthenticationAttribute))]
    [TypeFilter(typeof(PermissionCheckByBasicAttribute),
        Arguments = new object[] { Functions.Config_Delete, AppScope.Config })]
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id, EnvString env)
    {
        var result = await _configurationManagementService.DeleteAsync(
            new DeleteConfigurationCommand(id, env.Value));
        if (result.Succeeded) return NoContent();

        Response.StatusCode = 400;
        return Json(new
        {
            message = result.Error == ApplicationError.NotFound
                ? "未找到对应的配置项。"
                : "删除配置失败，请查看错误日志"
        });
    }

    private static string GetCreateErrorMessage(ApplicationError error, string appId)
    {
        return error switch
        {
            ApplicationError.NotFound => Messages.AppNotExists(appId),
            ApplicationError.Conflict => Messages.ConfigExists,
            _ => Messages.CreateConfigFailed
        };
    }

    private async Task<string> GetUpdateErrorMessage(
        ApplicationError error,
        string appId,
        string configurationId,
        string environment)
    {
        if (error == ApplicationError.Conflict) return Messages.ConfigKeyExists;

        if (error == ApplicationError.NotFound)
        {
            var config = await _configService.GetAsync(configurationId, environment);
            return config == null ? Messages.ConfigNotFound : Messages.AppNotExists(appId);
        }

        return "修改配置失败，请查看错误日志。";
    }

    private (bool, string) CheckRequired(ApiConfigVM model)
    {
        if (string.IsNullOrEmpty(model.Key)) return (false, "Key is required");
        if (string.IsNullOrEmpty(model.AppId)) return (false, "AppId is required");

        return (true, "");
    }
}

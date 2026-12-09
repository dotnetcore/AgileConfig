using System.Net;
using System.Net.Http.Headers;
using Agile.Config.Protocol;
using AgileConfig.Server.Common;
using AgileConfig.Server.Common.EventBus;
using AgileConfig.Server.Common.RestClient;
using AgileConfig.Server.Data.Entity;
using AgileConfig.Server.Event;
using AgileConfig.Server.IService;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.EventHandler;

public class ServiceRegisterHandler : IEventHandler<ServiceRegisteredEvent>
{
    private readonly IClientBroadcaster _clients;
    private readonly ISysLogService _sysLogService;

    public ServiceRegisterHandler(IClientBroadcaster clients, ISysLogService sysLogService)
    {
        _clients = clients;
        _sysLogService = sysLogService;
    }

    public async Task Handle(IEvent evt)
    {
        var evtInstance = evt as ServiceRegisteredEvent;
        RegistryClients.Reload(_clients);

        await _sysLogService.AddSysLogAsync(new SysLog
        {
            LogTime = DateTime.Now,
            LogType = SysLogType.Normal,
            LogText = $"Service [{evtInstance.UniqueId}] registered successfully"
        });
    }
}

public class ServiceUnRegisterHandler : IEventHandler<ServiceUnRegisterEvent>
{
    private readonly IClientBroadcaster _clients;
    private readonly ISysLogService _sysLogService;

    public ServiceUnRegisterHandler(IClientBroadcaster clients, ISysLogService sysLogService)
    {
        _clients = clients;
        _sysLogService = sysLogService;
    }

    public async Task Handle(IEvent evt)
    {
        var evtInstance = evt as ServiceUnRegisterEvent;
        RegistryClients.Reload(_clients);

        await _sysLogService.AddSysLogAsync(new SysLog
        {
            LogTime = DateTime.Now,
            LogType = SysLogType.Normal,
            LogText = $"Service [{evtInstance.UniqueId}] unregistered successfully"
        });
    }
}

public class ServiceStatusUpdateHandler : IEventHandler<ServiceStatusUpdateEvent>
{
    private readonly IClientBroadcaster _clients;
    private readonly ILogger _logger;
    private readonly IRestClient _restClient;
    private readonly IServiceInfoService _serviceInfoService;
    private readonly ISysLogService _sysLogService;

    public ServiceStatusUpdateHandler(
        IClientBroadcaster clients,
        ILoggerFactory loggerFactory,
        IRestClient restClient,
        IServiceInfoService serviceInfoService,
        ISysLogService sysLogService
    )
    {
        _clients = clients;
        _restClient = restClient;
        _serviceInfoService = serviceInfoService;
        _sysLogService = sysLogService;
        _logger = loggerFactory.CreateLogger<ServiceStatusUpdateHandler>();
    }

    public async Task Handle(IEvent evt)
    {
        RegistryClients.Reload(_clients);

        var evtInstance = evt as ServiceStatusUpdateEvent;
        var id = evtInstance?.UniqueId;
        if (string.IsNullOrEmpty(id)) return;
        var service = await _serviceInfoService.GetByUniqueIdAsync(id);
        await _sysLogService.AddSysLogAsync(new SysLog
        {
            LogTime = DateTime.Now,
            LogType = SysLogType.Normal,
            LogText = $"Service [{id}] status updated to [{service.Status}]"
        });

        if (service != null && !string.IsNullOrWhiteSpace(service.AlarmUrl) &&
            service.Status == ServiceStatus.Unhealthy)
            // Notify when the service becomes unhealthy.
            _ = SendServiceOfflineMessageAsync(service);
    }

    private async Task SendServiceOfflineMessageAsync(ServiceInfo service)
    {
        var msg = new
        {
            UniqueId = service.Id,
            service.ServiceId,
            service.ServiceName,
            Time = DateTime.Now,
            Status = ServiceStatus.Unhealthy.ToString(),
            Message = "Service is unhealthy"
        };

        try
        {
            await FunctionUtil.TRYAsync(async () =>
            {
                var content = new StringContent("");
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                using var resp = await _restClient.PostAsync(service.AlarmUrl, null);

                resp.EnsureSuccessStatusCode();

                return resp.StatusCode == HttpStatusCode.OK;
            }, 5);
        }
        catch (Exception e)
        {
            _logger.LogError(e, $"try to send message to alarm url {service.AlarmUrl} but failed");
        }
    }
}

/// <summary>
///     Tells every client to reload its service list. The registry runs on the management node, whose broadcaster
///     also reaches the clients connected to service nodes.
/// </summary>
internal static class RegistryClients
{
    public static void Reload(IClientBroadcaster clients)
    {
        clients.SendActionToAll(new WebsocketAction
        {
            Module = ActionModule.RegisterCenter,
            Action = ActionConst.Reload
        });
    }
}
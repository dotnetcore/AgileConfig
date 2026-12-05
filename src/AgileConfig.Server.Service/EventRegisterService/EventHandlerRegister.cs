#nullable enable
using AgileConfig.Server.IService;

namespace AgileConfig.Server.Service.EventRegisterService;

public class EventHandlerRegister(
    SystemEventHandlersRegister sysLogRegister,
    ServiceInfoStatusUpdateEventHandlersRegister serviceInfoStatusUpdateRegister
) : IEventHandlerRegister
{
    private readonly IEventHandlerRegister? _serviceInfoStatusUpdateRegister = serviceInfoStatusUpdateRegister;
    private readonly IEventHandlerRegister? _sysLogRegister = sysLogRegister;

    public void Register()
    {
        _sysLogRegister?.Register();
        _serviceInfoStatusUpdateRegister?.Register();
    }
}
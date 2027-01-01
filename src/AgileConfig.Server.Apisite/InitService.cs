using System;
using System.Threading;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Metrics;
using AgileConfig.Server.IService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AgileConfig.Server.Apisite;

public class InitService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly InitializationState _initialization;
    private readonly TimeProvider _timeProvider;
    private IServiceScope _eventScope;
    private readonly ILogger _logger;
    private readonly IMeterService _meterService;

    public InitService(IServiceScopeFactory serviceScopeFactory,
        IMeterService meterService,
        ILogger<InitService> logger,
        InitializationState initialization,
        TimeProvider timeProvider)
    {
        _logger = logger;
        _meterService = meterService;
        _scopeFactory = serviceScopeFactory;
        _initialization = initialization;
        _timeProvider = timeProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!string.IsNullOrEmpty(Appsettings.OtlpMetricsEndpoint)) _meterService.Start();
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            IServiceScope scope = null;
            try
            {
                scope = _scopeFactory.CreateScope();
                var services = scope.ServiceProvider;
                var initializer = services.GetRequiredService<ISystemInitializationService>();
                if (!initializer.TryInitDefaultEnvironment())
                    throw new InvalidOperationException("Default environment initialization failed.");

                if (!initializer.TryInitJwtSecret() ||
                    !await initializer.TryInitSystemRolesAndPermissions() ||
                    !initializer.TryInitSaPassword() ||
                    !initializer.TryInitDefaultApp())
                    throw new InvalidOperationException("Admin console initialization failed.");

                // Keep later JWT option creation from depending on a live database.
                services.GetRequiredService<IJwtService>().GetSecurityKey();
                stoppingToken.ThrowIfCancellationRequested();

                services.GetRequiredService<IEventHandlerRegister>().Register();
                _eventScope = scope;
                scope = null;
                _initialization.MarkReady();
                _logger.LogInformation("Database initialization completed; the node is ready.");
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Database initialization failed; the node remains unavailable and will retry.");
            }
            finally
            {
                scope?.Dispose();
            }

            await Task.Delay(DatabaseMaintenanceService.RetryDelay(++failures), _timeProvider, stoppingToken);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        _eventScope?.Dispose();
    }
}
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bakery.Api.Services;

/// <summary>
/// Optional Step 5 background worker. It is fail-safe: unless Advisor:Enabled=true,
/// it does not create live windows or deviations. Manual admin endpoints remain available.
/// </summary>
public class AIAdvisorLiveMonitorHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AIAdvisorLiveMonitorHostedService> _logger;
    private readonly BackgroundWorkerMonitor _monitor;
    private readonly DistributedWorkerLease _lease;

    public AIAdvisorLiveMonitorHostedService(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<AIAdvisorLiveMonitorHostedService> logger,
        BackgroundWorkerMonitor monitor,
        DistributedWorkerLease lease)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
        _monitor = monitor;
        _lease = lease;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var intervalSeconds = Math.Clamp(_configuration.GetValue<int?>("Advisor:PollIntervalSeconds") ?? 300, 30, 3600);
            try
            {
                await _lease.RunOnceAsync(nameof(AIAdvisorLiveMonitorHostedService), async ct =>
                {
                    if (_configuration.GetValue<bool>("Advisor:Enabled"))
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var deviationMonitor = scope.ServiceProvider.GetRequiredService<AILiveDeviationMonitorService>();
                        await deviationMonitor.DetectLatestAsync(new AILiveDeviationMonitorService.DetectRequest(
                            RunId: null,
                            LiveWindowFeatureId: null,
                            CreateWindowIfMissing: true,
                            Force: false), ct);
                    }

                    _monitor.ReportSuccess(nameof(AIAdvisorLiveMonitorHostedService));
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _monitor.ReportFailure(nameof(AIAdvisorLiveMonitorHostedService), ex);
                _logger.LogWarning(ex, "AI Advisor Step 5 live monitor iteration failed");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}

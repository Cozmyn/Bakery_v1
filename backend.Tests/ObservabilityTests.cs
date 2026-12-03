using Bakery.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bakery.Api.Tests;

public class ObservabilityTests
{
    [Fact]
    public async Task BackgroundWorkerHealthCheck_IsHealthyDuringStartupGracePeriod()
    {
        var configuration = new ConfigurationBuilder().Build();
        var monitor = new BackgroundWorkerMonitor(configuration);
        var options = Options.Create(new ObservabilityOptions
        {
            WorkerStartupGraceSeconds = 60,
            WorkerStaleSeconds = 180,
            WorkerFailureThreshold = 3
        });

        var check = new BackgroundWorkerReadinessHealthCheck(monitor, options);
        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task BackgroundWorkerHealthCheck_BecomesUnhealthyAfterRepeatedFailures()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Observability:ExpectedWorkers"] = "TestWorker"
            })
            .Build();
        var monitor = new BackgroundWorkerMonitor(configuration);
        monitor.ReportFailure("TestWorker", new InvalidOperationException("one"));
        monitor.ReportFailure("TestWorker", new InvalidOperationException("two"));
        monitor.ReportFailure("TestWorker", new InvalidOperationException("three"));

        var options = Options.Create(new ObservabilityOptions
        {
            WorkerStartupGraceSeconds = 0,
            WorkerStaleSeconds = 180,
            WorkerFailureThreshold = 3
        });

        var check = new BackgroundWorkerReadinessHealthCheck(monitor, options);
        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }
}

using Bakery.Acquisition.Edge.Contracts;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Bakery.Acquisition.Edge.Services;

public sealed class EdgeReadinessHealthCheck : IHealthCheck
{
    private readonly EdgeHealthState _state;

    public EdgeReadinessHealthCheck(EdgeHealthState state)
    {
        _state = state;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var snapshot = _state.Snapshot();
        var data = new Dictionary<string, object>
        {
            ["serviceState"] = snapshot.State.ToString(),
            ["deviceCount"] = snapshot.DeviceCount,
            ["runningDeviceCount"] = snapshot.RunningDeviceCount,
            ["blockedDeviceCount"] = snapshot.BlockedDeviceCount,
            ["faultedDeviceCount"] = snapshot.FaultedDeviceCount,
            ["edgeBacklogCount"] = snapshot.EdgeBacklogCount,
            ["productionMode"] = snapshot.ProductionMode,
            ["hardwareRequired"] = snapshot.HardwareRequired
        };

        if (snapshot.FaultedDeviceCount > 0)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("One or more acquisition devices are faulted.", data: data));
        }

        if (snapshot.ProductionMode && snapshot.HardwareRequired && snapshot.BlockedDeviceCount > 0)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Production Edge readiness blocked because one or more physical devices or SDK dependencies are not verified.", data: data));
        }

        if (snapshot.BlockedDeviceCount > 0)
        {
            return Task.FromResult(HealthCheckResult.Degraded("One or more acquisition devices are blocked by missing SDK/hardware validation.", data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy("Edge acquisition service is ready.", data));
    }
}

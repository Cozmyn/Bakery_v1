namespace Bakery.Api.Services;

public sealed class WorkerRuntimeOptions
{
    /// <summary>
    /// ApiAndWorkers keeps the developer experience unchanged. Production should run ApiOnly for API replicas
    /// and WorkerOnly for the dedicated background worker process.
    /// </summary>
    public string Mode { get; set; } = "ApiAndWorkers";

    /// <summary>
    /// Redis-backed leases protect jobs from duplicate execution if more than one worker is started.
    /// </summary>
    public bool DistributedLeasesEnabled { get; set; } = true;

    public int LeaseTtlSeconds { get; set; } = 45;

    public int LeaseAcquireRetryJitterMilliseconds { get; set; } = 250;

    public bool ApiEnabled => Mode.Equals("ApiAndWorkers", StringComparison.OrdinalIgnoreCase) ||
                              Mode.Equals("ApiOnly", StringComparison.OrdinalIgnoreCase);

    public bool WorkersEnabled => Mode.Equals("ApiAndWorkers", StringComparison.OrdinalIgnoreCase) ||
                                  Mode.Equals("WorkerOnly", StringComparison.OrdinalIgnoreCase);
}

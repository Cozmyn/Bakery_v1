using System.Collections.Concurrent;
using Prometheus;

namespace Bakery.Api.Services;

public sealed class BackgroundWorkerMonitor
{
    private static readonly Counter WorkerCycleCounter = Metrics.CreateCounter(
        "bakery_worker_cycles_total",
        "Background worker cycle outcomes.",
        new CounterConfiguration { LabelNames = new[] { "worker", "outcome" } });

    private static readonly Gauge WorkerLastSuccessTimestamp = Metrics.CreateGauge(
        "bakery_worker_last_success_timestamp_seconds",
        "Unix timestamp of the last successful worker cycle.",
        new GaugeConfiguration { LabelNames = new[] { "worker" } });

    private static readonly Gauge WorkerConsecutiveFailures = Metrics.CreateGauge(
        "bakery_worker_consecutive_failures",
        "Number of consecutive failures per background worker.",
        new GaugeConfiguration { LabelNames = new[] { "worker" } });

    private readonly ConcurrentDictionary<string, WorkerState> _states = new(StringComparer.OrdinalIgnoreCase);

    public BackgroundWorkerMonitor(IConfiguration configuration)
    {
        CreatedAtUtc = DateTime.UtcNow;
        foreach (var worker in ExpectedWorkers(configuration))
        {
            _states.TryAdd(worker, new WorkerState(worker, null, null, 0, "NotStarted"));
        }
    }

    public DateTime CreatedAtUtc { get; }

    public IReadOnlyCollection<WorkerState> Snapshot() => _states.Values.OrderBy(x => x.Name).ToArray();

    public void ReportSuccess(string workerName)
    {
        var now = DateTime.UtcNow;
        _states.AddOrUpdate(workerName,
            new WorkerState(workerName, now, null, 0, "Healthy"),
            (_, previous) => previous with
            {
                LastSuccessUtc = now,
                LastFailureUtc = null,
                ConsecutiveFailures = 0,
                Status = "Healthy"
            });
        WorkerCycleCounter.WithLabels(workerName, "success").Inc();
        WorkerLastSuccessTimestamp.WithLabels(workerName).Set(new DateTimeOffset(now).ToUnixTimeSeconds());
        WorkerConsecutiveFailures.WithLabels(workerName).Set(0);
    }

    public void ReportFailure(string workerName, Exception exception)
    {
        var now = DateTime.UtcNow;
        _states.AddOrUpdate(workerName,
            new WorkerState(workerName, null, now, 1, exception.GetType().Name),
            (_, previous) => previous with
            {
                LastFailureUtc = now,
                ConsecutiveFailures = previous.ConsecutiveFailures + 1,
                Status = exception.GetType().Name
            });
        WorkerCycleCounter.WithLabels(workerName, "failure").Inc();
        WorkerConsecutiveFailures.WithLabels(workerName).Set(_states[workerName].ConsecutiveFailures);
    }

    private static IEnumerable<string> ExpectedWorkers(IConfiguration configuration)
    {
        var mode = configuration.GetValue<string>("BackgroundWorkers:Mode") ?? "ApiAndWorkers";
        if (mode.Equals("ApiOnly", StringComparison.OrdinalIgnoreCase))
        {
            return Array.Empty<string>();
        }

        var configured = configuration.GetValue<string>("Observability:ExpectedWorkers");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        var workers = new List<string>
        {
            nameof(LineMonitoringService),
            nameof(TrackingJobService),
            nameof(RunClosingService),
            nameof(AlertingService)
        };

        if (configuration.GetValue<bool?>("BackgroundWorkers:AnalyticsBucketRollup:Enabled") ?? true)
        {
            workers.Add(nameof(AnalyticsBucketRollupWorker));
        }

        workers.Add(nameof(AIAdvisorLiveMonitorHostedService));
        return workers;
    }
}

public sealed record WorkerState(
    string Name,
    DateTime? LastSuccessUtc,
    DateTime? LastFailureUtc,
    int ConsecutiveFailures,
    string Status);

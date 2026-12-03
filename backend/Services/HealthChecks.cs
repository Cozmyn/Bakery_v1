using Bakery.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Bakery.Api.Services;

public sealed class LivenessHealthCheck : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(HealthCheckResult.Healthy("Process is running."));
    }
}

public sealed class DatabaseReadinessHealthCheck : IHealthCheck
{
    private readonly IServiceScopeFactory _scopeFactory;

    public DatabaseReadinessHealthCheck(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var canConnect = await db.Database.CanConnectAsync(cancellationToken);
            if (!canConnect)
            {
                return HealthCheckResult.Unhealthy("PostgreSQL connection check returned false.");
            }

            await db.Database.ExecuteSqlRawAsync("SELECT 1", cancellationToken);
            return HealthCheckResult.Healthy("PostgreSQL is reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL readiness check failed.", ex);
        }
    }
}


public sealed class TimescaleDbReadinessHealthCheck : IHealthCheck
{
    private static readonly string[] ExpectedHypertables =
    {
        "MeasurementEvents",
        "VisualDefectEvents",
        "EncoderEvents",
        "OperatorEvents",
        "LineTelemetryEvents",
        "PackagingLoadEvents",
        "PackagingWeightEvents",
        "AnalyticsBuckets20",
        "IndustrialCameraHealthFacts",
        "IndustrialPieceAcquisitionMetricFacts"
    };

    private readonly IServiceScopeFactory _scopeFactory;

    public TimescaleDbReadinessHealthCheck(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var connection = db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync(cancellationToken);
            }

            await using (var extensionCommand = connection.CreateCommand())
            {
                extensionCommand.CommandText = "SELECT EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'timescaledb');";
                var extensionResult = await extensionCommand.ExecuteScalarAsync(cancellationToken);
                if (extensionResult is not bool hasExtension || !hasExtension)
                {
                    return HealthCheckResult.Unhealthy("TimescaleDB extension is not installed in the database.");
                }
            }

            await using var hypertableCommand = connection.CreateCommand();
            hypertableCommand.CommandText = @"
SELECT hypertable_name
FROM timescaledb_information.hypertables
WHERE hypertable_schema = 'public'
  AND hypertable_name IN (
    'MeasurementEvents',
    'VisualDefectEvents',
    'EncoderEvents',
    'OperatorEvents',
    'LineTelemetryEvents',
    'PackagingLoadEvents',
    'PackagingWeightEvents',
    'AnalyticsBuckets20',
    'IndustrialCameraHealthFacts',
    'IndustrialPieceAcquisitionMetricFacts'
  );";

            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var reader = await hypertableCommand.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    found.Add(reader.GetString(0));
                }
            }

            var missing = ExpectedHypertables.Where(x => !found.Contains(x)).ToArray();
            var data = new Dictionary<string, object>
            {
                ["expectedHypertables"] = ExpectedHypertables,
                ["foundHypertables"] = found.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray(),
                ["missingHypertables"] = missing
            };

            if (missing.Length > 0)
            {
                return HealthCheckResult.Unhealthy(
                    "TimescaleDB is installed, but one or more required hypertables are missing: " + string.Join(", ", missing),
                    data: data);
            }

            return HealthCheckResult.Healthy("TimescaleDB extension and expected hypertables are available.", data);
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("TimescaleDB readiness check failed.", ex);
        }
    }
}


public sealed class AcquisitionReadinessHealthCheck : IHealthCheck
{
    private readonly AcquisitionSourceCatalog _catalog;
    private readonly IOptions<AcquisitionOptions> _options;
    private readonly IOptions<IndustrialAcquisitionOptions> _industrialOptions;

    public AcquisitionReadinessHealthCheck(
        AcquisitionSourceCatalog catalog,
        IOptions<AcquisitionOptions> options,
        IOptions<IndustrialAcquisitionOptions> industrialOptions)
    {
        _catalog = catalog;
        _options = options;
        _industrialOptions = industrialOptions;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var options = _options.Value;
        var industrialOptions = _industrialOptions.Value;
        var active = _catalog.ActiveSource();
        if (active is null)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy($"Configured acquisition source '{options.ActiveSourceId}' is not registered."));
        }

        var descriptor = active.Descriptor;
        var health = active.GetHealth();
        var data = new Dictionary<string, object>
        {
            ["sourceId"] = health.SourceId,
            ["isSimulator"] = descriptor.IsSimulator,
            ["isImplemented"] = descriptor.IsImplemented,
            ["industrialProductionMode"] = industrialOptions.ProductionMode,
            ["state"] = health.State.ToString(),
            ["lastEventUtc"] = health.LastEventUtc?.ToString("O") ?? string.Empty,
            ["lastSequence"] = health.LastSequence ?? 0,
            ["droppedFrameCount"] = health.DroppedFrameCount,
            ["bufferedItemCount"] = health.BufferedItemCount ?? 0,
            ["bufferCapacity"] = health.BufferCapacity ?? 0
        };

        if (industrialOptions.ProductionMode && descriptor.IsSimulator && !industrialOptions.AllowSimulatorInProduction)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(
                "Industrial ProductionMode rejects simulator acquisition as a real hardware source.",
                data: data));
        }

        if (industrialOptions.RequireRealHardwareForReadiness && !descriptor.IsImplemented)
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                $"Configured acquisition source '{descriptor.SourceId}' is not an implemented real hardware source.",
                data: data));
        }

        if (health.State == AcquisitionSourceState.Faulted)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(health.StatusMessage, data: data));
        }

        if (options.RequireRunningForReadiness && health.State != AcquisitionSourceState.Running)
        {
            return Task.FromResult(HealthCheckResult.Degraded($"Acquisition source is {health.State}, not running.", data: data));
        }

        if (health.State == AcquisitionSourceState.Degraded)
        {
            return Task.FromResult(HealthCheckResult.Degraded(health.StatusMessage, data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy($"Acquisition source '{health.SourceId}' is available ({health.State}).", data));
    }
}

public sealed class RedisReadinessHealthCheck : IHealthCheck
{
    private readonly IConnectionMultiplexer _redis;

    public RedisReadinessHealthCheck(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!_redis.IsConnected)
            {
                return HealthCheckResult.Unhealthy("Redis multiplexer is disconnected.");
            }

            var db = _redis.GetDatabase();
            var latency = await db.PingAsync();
            return HealthCheckResult.Healthy("Redis is reachable.", new Dictionary<string, object>
            {
                ["latencyMs"] = latency.TotalMilliseconds
            });
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis readiness check failed.", ex);
        }
    }
}

public sealed class BackgroundWorkerReadinessHealthCheck : IHealthCheck
{
    private readonly BackgroundWorkerMonitor _monitor;
    private readonly IOptions<ObservabilityOptions> _options;

    public BackgroundWorkerReadinessHealthCheck(BackgroundWorkerMonitor monitor, IOptions<ObservabilityOptions> options)
    {
        _monitor = monitor;
        _options = options;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        var now = DateTime.UtcNow;
        var startupAgeSeconds = (now - _monitor.CreatedAtUtc).TotalSeconds;
        var states = _monitor.Snapshot();

        if (startupAgeSeconds < opts.WorkerStartupGraceSeconds)
        {
            return Task.FromResult(HealthCheckResult.Healthy("Background workers are inside startup grace period."));
        }

        var stale = states
            .Where(x => x.LastSuccessUtc.HasValue && (now - x.LastSuccessUtc.Value).TotalSeconds > opts.WorkerStaleSeconds)
            .Select(x => x.Name)
            .ToArray();

        var neverStarted = states
            .Where(x => !x.LastSuccessUtc.HasValue && !x.LastFailureUtc.HasValue)
            .Select(x => x.Name)
            .ToArray();

        var failing = states
            .Where(x => x.ConsecutiveFailures >= opts.WorkerFailureThreshold)
            .Select(x => $"{x.Name}:{x.ConsecutiveFailures}")
            .ToArray();

        var data = states.ToDictionary(
            x => x.Name,
            x => (object)new
            {
                x.LastSuccessUtc,
                x.LastFailureUtc,
                x.ConsecutiveFailures,
                x.Status
            },
            StringComparer.OrdinalIgnoreCase);

        if (failing.Length > 0)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy($"Background worker failures exceed threshold: {string.Join(", ", failing)}", data: data));
        }

        if (stale.Length > 0 || neverStarted.Length > 0)
        {
            return Task.FromResult(HealthCheckResult.Degraded($"Background worker heartbeat warning. Stale: {string.Join(", ", stale)}. Not started: {string.Join(", ", neverStarted)}", data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy("Background workers are reporting heartbeats.", data));
    }
}

public sealed class AcquisitionIngestReadinessHealthCheck : IHealthCheck
{
    private readonly AcquisitionIngestWriter _writer;
    private readonly IOptions<IndustrialAcquisitionOptions> _options;

    public AcquisitionIngestReadinessHealthCheck(AcquisitionIngestWriter writer, IOptions<IndustrialAcquisitionOptions> options)
    {
        _writer = writer;
        _options = options;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var snapshot = _writer.Snapshot();
        var capacity = Math.Max(1, _options.Value.IngestQueueCapacity);
        var fillPct = 100m * snapshot.QueueDepth / capacity;
        var data = new Dictionary<string, object>
        {
            ["queueDepth"] = snapshot.QueueDepth,
            ["queueCapacity"] = snapshot.QueueCapacity,
            ["fillPct"] = fillPct,
            ["acceptedBatches"] = snapshot.AcceptedBatches,
            ["writtenBatches"] = snapshot.WrittenBatches,
            ["deadLetteredBatches"] = snapshot.DeadLetteredBatches,
            ["lastAcceptedUtc"] = snapshot.LastAcceptedUtc?.ToString("O") ?? string.Empty,
            ["lastWrittenUtc"] = snapshot.LastWrittenUtc?.ToString("O") ?? string.Empty,
            ["lastError"] = snapshot.LastError ?? string.Empty
        };

        if (fillPct >= 90m)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Industrial acquisition ingest backlog is above 90% capacity.", data: data));
        }

        if (fillPct >= 70m || snapshot.DeadLetteredBatches > 0)
        {
            return Task.FromResult(HealthCheckResult.Degraded("Industrial acquisition ingest has backlog pressure or dead-lettered batches.", data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy("Industrial acquisition ingest queue is available.", data));
    }
}

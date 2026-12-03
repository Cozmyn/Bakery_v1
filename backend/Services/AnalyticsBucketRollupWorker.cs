using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public sealed class AnalyticsBucketRollupOptions
{
    public bool Enabled { get; set; } = true;
    public int InitialDelaySeconds { get; set; } = 5;
    public int IntervalSeconds { get; set; } = 30;
    public int MaxRunsPerCycle { get; set; } = 5;
    public int RecentlyClosedLookbackMinutes { get; set; } = 180;
}

/// <summary>
/// Owns persisted 20-minute bucket creation/finalization outside request handlers.
/// Analytics and Reports endpoints should read AnalyticsBuckets20 instead of recomputing
/// buckets during page load. This reduces repeated heavy range queries and keeps bucket
/// updates idempotent under a Redis-backed distributed worker lease.
/// </summary>
public sealed class AnalyticsBucketRollupWorker : BackgroundService
{
    private static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AnalyticsBucketRollupWorker> _logger;
    private readonly BackgroundWorkerMonitor _monitor;
    private readonly DistributedWorkerLease _lease;
    private readonly AnalyticsBucketRollupOptions _options;

    public AnalyticsBucketRollupWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<AnalyticsBucketRollupWorker> logger,
        BackgroundWorkerMonitor monitor,
        DistributedWorkerLease lease,
        IOptions<AnalyticsBucketRollupOptions> options)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _monitor = monitor;
        _lease = lease;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("{WorkerName} is disabled by configuration.", nameof(AnalyticsBucketRollupWorker));
            return;
        }

        var initialDelay = TimeSpan.FromSeconds(Math.Clamp(_options.InitialDelaySeconds, 0, 300));
        if (initialDelay > TimeSpan.Zero)
        {
            await Task.Delay(initialDelay, stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _lease.RunOnceAsync(nameof(AnalyticsBucketRollupWorker), async ct =>
                {
                    var updatedRuns = await Tick(ct);
                    _monitor.ReportSuccess(nameof(AnalyticsBucketRollupWorker));
                    if (updatedRuns > 0)
                    {
                        _logger.LogInformation("{WorkerName} updated persisted 20-minute buckets for {RunCount} run(s).",
                            nameof(AnalyticsBucketRollupWorker), updatedRuns);
                    }
                }, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown.
            }
            catch (Exception ex)
            {
                _monitor.ReportFailure(nameof(AnalyticsBucketRollupWorker), ex);
                _logger.LogWarning(ex, "{WorkerName} tick failed.", nameof(AnalyticsBucketRollupWorker));
            }

            var interval = TimeSpan.FromSeconds(Math.Clamp(_options.IntervalSeconds, (int)MinimumInterval.TotalSeconds, 3600));
            await Task.Delay(interval, stoppingToken);
        }
    }

    private async Task<int> Tick(CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bucketService = scope.ServiceProvider.GetRequiredService<AnalyticsBucketService>();

        var runIds = await SelectRunsToRollup(db, ct);
        var updatedRuns = 0;

        foreach (var runId in runIds)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await bucketService.EnsureBuckets20(runId, 20, ct);
                updatedRuns++;
            }
            catch (DbUpdateException ex)
            {
                // A unique constraint on (RunId, BucketStartUtc) is expected to protect from
                // duplicates. If a racing worker/process inserts first, the next cycle will
                // read and update the existing bucket. Log and continue instead of failing all runs.
                _logger.LogWarning(ex, "Bucket rollup update conflicted for run {RunId}; it will be retried on the next cycle.", runId);
            }
        }

        return updatedRuns;
    }

    private async Task<IReadOnlyList<Guid>> SelectRunsToRollup(AppDbContext db, CancellationToken ct)
    {
        var maxRuns = Math.Clamp(_options.MaxRunsPerCycle, 1, 50);
        var recentlyClosedCutoff = DateTime.UtcNow.AddMinutes(-Math.Clamp(_options.RecentlyClosedLookbackMinutes, 5, 7 * 24 * 60));

        var activeOrRecent = await db.Runs.AsNoTracking()
            .Where(r =>
                r.Status == RunStatus.Running ||
                r.Status == RunStatus.Draining ||
                (r.EndUtc != null && r.EndUtc >= recentlyClosedCutoff))
            .OrderBy(r => r.Status == RunStatus.Running ? 0 : r.Status == RunStatus.Draining ? 1 : 2)
            .ThenByDescending(r => r.StartUtc)
            .Take(maxRuns)
            .Select(r => r.Id)
            .ToListAsync(ct);

        var needsFinalization = await db.AnalyticsBuckets20.AsNoTracking()
            .Where(b => !b.IsFinal)
            .OrderByDescending(b => b.BucketStartUtc)
            .Select(b => b.RunId)
            .Distinct()
            .Take(maxRuns)
            .ToListAsync(ct);

        return activeOrRecent
            .Concat(needsFinalization)
            .Distinct()
            .Take(maxRuns)
            .ToArray();
    }
}

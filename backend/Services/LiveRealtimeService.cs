using System.Collections.Concurrent;
using System.Text.Json;
using Bakery.Api.Hubs;
using Bakery.Api.Models;
using Microsoft.AspNetCore.SignalR;
using StackExchange.Redis;

namespace Bakery.Api.Services;

public interface ILiveRealtimeService
{
    Task<LiveRealtimeSnapshot> GetSnapshotAsync(CancellationToken ct = default);
    Task<IReadOnlyList<LiveRealtimeEventEnvelope>> ReadReplayAsync(string? afterEventId, int count = 100, CancellationToken ct = default);
    Task PublishRunAsync(Run run, Product? product, IEnumerable<Batch>? batches, string reason, CancellationToken ct = default);
    Task PublishMeasurementsAsync(IEnumerable<MeasurementEvent> events, CancellationToken ct = default);
    Task PublishVisualDefectsAsync(IEnumerable<VisualDefectEvent> events, CancellationToken ct = default);
    Task PublishTelemetryAsync(LineTelemetryEvent telemetry, Product? product = null, CancellationToken ct = default);
    Task PublishPackagingLoadAsync(PackagingLoadEvent load, Product? product = null, CancellationToken ct = default);
    Task PublishPackagingWeightAsync(PackagingWeightEvent weight, Product? product = null, CancellationToken ct = default);
    Task PublishPromptsAsync(Guid runId, IEnumerable<OperatorPrompt> prompts, CancellationToken ct = default);
    Task PublishAlertsAsync(Guid runId, IEnumerable<Alert> alerts, CancellationToken ct = default);
}

public sealed class LiveRealtimeService : ILiveRealtimeService
{
    private const string StreamKey = "bakery:live:v1:events";
    private const string SnapshotKey = "bakery:live:v1:snapshot";
    private static readonly TimeSpan SnapshotTtl = TimeSpan.FromHours(8);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IConnectionMultiplexer _redis;
    private readonly IHubContext<LiveHub> _hub;
    private readonly ILogger<LiveRealtimeService> _logger;
    private readonly object _snapshotLock = new();
    private readonly object _eventsLock = new();
    private readonly List<LiveRealtimeEventEnvelope> _memoryReplay = new();
    private LiveRealtimeSnapshot _snapshot = new() { GeneratedAtUtc = DateTime.UtcNow };
    private long _memorySequence;

    public LiveRealtimeService(IConnectionMultiplexer redis, IHubContext<LiveHub> hub, ILogger<LiveRealtimeService> logger)
    {
        _redis = redis;
        _hub = hub;
        _logger = logger;
    }

    public async Task<LiveRealtimeSnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        LiveRealtimeSnapshot memorySnapshot;
        lock (_snapshotLock)
        {
            memorySnapshot = _snapshot.Clone();
        }

        var redisSnapshot = await TryReadRedisSnapshotAsync(ct);
        if (redisSnapshot is null) return memorySnapshot;

        return memorySnapshot.GeneratedAtUtc > redisSnapshot.GeneratedAtUtc ? memorySnapshot : redisSnapshot;
    }

    public async Task<IReadOnlyList<LiveRealtimeEventEnvelope>> ReadReplayAsync(string? afterEventId, int count = 100, CancellationToken ct = default)
    {
        count = Math.Clamp(count, 1, 500);
        if (string.IsNullOrWhiteSpace(afterEventId)) afterEventId = "0-0";

        var redisEvents = await TryReadRedisEventsAsync(afterEventId, count, ct);
        if (redisEvents is not null) return redisEvents;

        lock (_eventsLock)
        {
            return _memoryReplay
                .Where(x => IsAfterMemoryEvent(x.EventId, afterEventId))
                .Take(count)
                .Select(x => x.Clone())
                .ToList();
        }
    }

    public async Task PublishRunAsync(Run run, Product? product, IEnumerable<Batch>? batches, string reason, CancellationToken ct = default)
    {
        LiveRealtimeSnapshot snapshot;
        lock (_snapshotLock)
        {
            if (run.Status is RunStatus.Running or RunStatus.Draining)
            {
                _snapshot.Running = true;
                _snapshot.RunId = run.Id;
                _snapshot.LineId = run.LineId;
                _snapshot.Status = run.Status.ToString();
                _snapshot.ProductionEndUtc = run.ProductionEndUtc;
                _snapshot.Run = LiveRunDto.From(run, product, batches);
            }
            else if (_snapshot.RunId == run.Id)
            {
                _snapshot.Running = false;
                _snapshot.Status = run.Status.ToString();
                _snapshot.ProductionEndUtc = run.ProductionEndUtc;
                _snapshot.Run = LiveRunDto.From(run, product, batches);
            }

            _snapshot.GeneratedAtUtc = DateTime.UtcNow;
            snapshot = _snapshot.Clone();
        }

        await AppendSnapshotEventAsync("run", reason, snapshot, ct);
    }

    public async Task PublishMeasurementsAsync(IEnumerable<MeasurementEvent> events, CancellationToken ct = default)
    {
        var list = events.OrderBy(x => x.TsUtc).ToList();
        if (list.Count == 0) return;

        LiveRealtimeSnapshot snapshot;
        lock (_snapshotLock)
        {
            foreach (var e in list)
            {
                ApplyRunIdentity(e.RunId, e.TsUtc);
                var point = e.Point.ToString();
                var dto = LivePieceDto.From(e);
                if (!_snapshot.Points.TryGetValue(point, out var pointSnapshot))
                {
                    pointSnapshot = new LivePointSnapshot { Running = true, RunId = e.RunId, Point = point };
                    _snapshot.Points[point] = pointSnapshot;
                }

                pointSnapshot.Running = true;
                pointSnapshot.RunId = e.RunId;
                pointSnapshot.Point = point;
                pointSnapshot.LastUpdatedUtc = DateTime.UtcNow;

                if (e.Point is PointCode.P1 or PointCode.P2)
                {
                    if (e.RowIndex is not null && e.RowIndex != pointSnapshot.RowIndex)
                    {
                        pointSnapshot.RowIndex = e.RowIndex;
                        pointSnapshot.Pieces.Clear();
                    }

                    pointSnapshot.Pieces.RemoveAll(x => x.PieceUid == dto.PieceUid || (dto.PosInRow is not null && x.PosInRow == dto.PosInRow));
                    pointSnapshot.Pieces.Add(dto);
                    pointSnapshot.Pieces = pointSnapshot.Pieces
                        .OrderBy(x => x.PosInRow ?? int.MaxValue)
                        .ThenBy(x => x.TsUtc)
                        .Take(24)
                        .ToList();
                }
                else
                {
                    pointSnapshot.Pieces.Insert(0, dto);
                    pointSnapshot.Pieces = pointSnapshot.Pieces
                        .GroupBy(x => x.PieceUid ?? $"{x.TsUtc:O}:{x.PieceSeqIndex}")
                        .Select(g => g.First())
                        .OrderByDescending(x => x.TsUtc)
                        .Take(30)
                        .ToList();
                }
            }

            _snapshot.GeneratedAtUtc = DateTime.UtcNow;
            snapshot = _snapshot.Clone();
        }

        await AppendSnapshotEventAsync("measurements", "live_measurements", snapshot, ct);
    }

    public async Task PublishVisualDefectsAsync(IEnumerable<VisualDefectEvent> events, CancellationToken ct = default)
    {
        var list = events.OrderBy(x => x.TsUtc).ToList();
        if (list.Count == 0) return;

        LiveRealtimeSnapshot snapshot;
        lock (_snapshotLock)
        {
            foreach (var e in list)
            {
                ApplyRunIdentity(e.RunId, e.TsUtc);
                _snapshot.Vis.Total += 1;
                if (e.IsDefect)
                {
                    _snapshot.Vis.Defects += 1;
                    _snapshot.Defects.Insert(0, LiveDefectDto.From(e));
                }
            }

            _snapshot.Vis.Good = Math.Max(0, _snapshot.Vis.Total - _snapshot.Vis.Defects);
            _snapshot.Vis.DefectRate = _snapshot.Vis.Total > 0 ? Math.Round((decimal)_snapshot.Vis.Defects / _snapshot.Vis.Total, 4) : 0m;
            _snapshot.Defects = _snapshot.Defects
                .GroupBy(x => x.Id)
                .Select(g => g.First())
                .OrderByDescending(x => x.TsUtc)
                .Take(16)
                .ToList();
            _snapshot.GeneratedAtUtc = DateTime.UtcNow;
            snapshot = _snapshot.Clone();
        }

        await AppendSnapshotEventAsync("vision", "live_vision", snapshot, ct);
    }

    public async Task PublishTelemetryAsync(LineTelemetryEvent telemetry, Product? product = null, CancellationToken ct = default)
    {
        LiveRealtimeSnapshot snapshot;
        lock (_snapshotLock)
        {
            ApplyRunIdentity(telemetry.RunId, telemetry.TsUtc);
            EnsureTelemetrySnapshot(telemetry.RunId, product).Telemetry = ProcessTelemetryDto.From(telemetry);
            _snapshot.GeneratedAtUtc = DateTime.UtcNow;
            snapshot = _snapshot.Clone();
        }

        await AppendSnapshotEventAsync("telemetry", "live_telemetry", snapshot, ct);
    }

    public async Task PublishPackagingLoadAsync(PackagingLoadEvent load, Product? product = null, CancellationToken ct = default)
    {
        LiveRealtimeSnapshot snapshot;
        lock (_snapshotLock)
        {
            ApplyRunIdentity(load.RunId, load.TsUtc);
            var telemetry = EnsureTelemetrySnapshot(load.RunId, product);
            telemetry.Packaging ??= new PackagingSnapshotDto();
            telemetry.Packaging.LastLoad = PackagingLoadDto.From(load);
            telemetry.Packaging.ProductsLast20.Insert(0, load.ProductsInBox);
            telemetry.Packaging.ProductsLast20 = telemetry.Packaging.ProductsLast20.Take(20).ToList();
            telemetry.Packaging.LoadSampleCount = telemetry.Packaging.ProductsLast20.Count;
            telemetry.Packaging.AvgProductsLast20 = telemetry.Packaging.LoadSampleCount > 0
                ? Math.Round(telemetry.Packaging.ProductsLast20.Average(x => (decimal)x), 2)
                : null;
            _snapshot.GeneratedAtUtc = DateTime.UtcNow;
            snapshot = _snapshot.Clone();
        }

        await AppendSnapshotEventAsync("packaging_load", "live_packaging_load", snapshot, ct);
    }

    public async Task PublishPackagingWeightAsync(PackagingWeightEvent weight, Product? product = null, CancellationToken ct = default)
    {
        LiveRealtimeSnapshot snapshot;
        lock (_snapshotLock)
        {
            ApplyRunIdentity(weight.RunId, weight.TsUtc);
            var telemetry = EnsureTelemetrySnapshot(weight.RunId, product);
            telemetry.Packaging ??= new PackagingSnapshotDto();
            telemetry.Packaging.WeightLast20.Insert(0, weight.WeightG);
            telemetry.Packaging.WeightLast20 = telemetry.Packaging.WeightLast20.Take(20).ToList();
            telemetry.Packaging.WeightSampleCount = telemetry.Packaging.WeightLast20.Count;
            telemetry.Packaging.AvgWeightLast20G = telemetry.Packaging.WeightSampleCount > 0
                ? Math.Round(telemetry.Packaging.WeightLast20.Average(), 1)
                : null;
            _snapshot.GeneratedAtUtc = DateTime.UtcNow;
            snapshot = _snapshot.Clone();
        }

        await AppendSnapshotEventAsync("packaging_weight", "live_packaging_weight", snapshot, ct);
    }

    public async Task PublishPromptsAsync(Guid runId, IEnumerable<OperatorPrompt> prompts, CancellationToken ct = default)
    {
        LiveRealtimeSnapshot snapshot;
        lock (_snapshotLock)
        {
            ApplyRunIdentity(runId, DateTime.UtcNow);
            _snapshot.Prompts = prompts
                .Where(x => x.Status == PromptStatus.Open)
                .OrderByDescending(x => x.TriggeredAtUtc)
                .Take(20)
                .Select(LivePromptDto.From)
                .ToList();
            _snapshot.GeneratedAtUtc = DateTime.UtcNow;
            snapshot = _snapshot.Clone();
        }

        await AppendSnapshotEventAsync("prompts", "live_prompts", snapshot, ct);
    }

    public async Task PublishAlertsAsync(Guid runId, IEnumerable<Alert> alerts, CancellationToken ct = default)
    {
        LiveRealtimeSnapshot snapshot;
        lock (_snapshotLock)
        {
            ApplyRunIdentity(runId, DateTime.UtcNow);
            var now = DateTime.UtcNow;
            _snapshot.Alerts = alerts
                .Where(x => x.Status != AlertStatus.Closed)
                .Where(x => x.Status != AlertStatus.Snoozed || (x.SnoozedUntilUtc is not null && x.SnoozedUntilUtc <= now))
                .OrderByDescending(x => x.Severity)
                .ThenByDescending(x => x.TriggeredAtUtc)
                .Take(20)
                .Select(LiveAlertDto.From)
                .ToList();
            _snapshot.GeneratedAtUtc = DateTime.UtcNow;
            snapshot = _snapshot.Clone();
        }

        await AppendSnapshotEventAsync("alerts", "live_alerts", snapshot, ct);
    }

    private LiveTelemetrySnapshotDto EnsureTelemetrySnapshot(Guid runId, Product? product)
    {
        _snapshot.TelemetrySnapshot ??= new LiveTelemetrySnapshotDto { Running = true, RunId = runId };
        _snapshot.TelemetrySnapshot.Running = true;
        _snapshot.TelemetrySnapshot.RunId = runId;
        if (product is not null)
        {
            _snapshot.TelemetrySnapshot.Product = ProductDto.From(product);
        }
        else if (_snapshot.Run?.Product is not null)
        {
            _snapshot.TelemetrySnapshot.Product = _snapshot.Run.Product;
        }
        return _snapshot.TelemetrySnapshot;
    }

    private void ApplyRunIdentity(Guid runId, DateTime tsUtc)
    {
        if (_snapshot.RunId != runId)
        {
            _snapshot = new LiveRealtimeSnapshot
            {
                Running = true,
                RunId = runId,
                GeneratedAtUtc = DateTime.UtcNow,
                Source = "live-state"
            };
        }

        _snapshot.Running = true;
        _snapshot.RunId = runId;
        _snapshot.GeneratedAtUtc = DateTime.UtcNow;
        _snapshot.LastOperationalEventUtc = tsUtc;
    }

    private async Task AppendSnapshotEventAsync(string eventType, string reason, LiveRealtimeSnapshot snapshot, CancellationToken ct)
    {
        var envelope = new LiveRealtimeEventEnvelope
        {
            Type = eventType,
            Reason = reason,
            TsUtc = DateTime.UtcNow,
            RunId = snapshot.RunId,
            LineId = snapshot.LineId,
            Snapshot = snapshot.Clone()
        };

        var eventId = await TryAppendRedisEventAsync(envelope, ct);
        if (string.IsNullOrWhiteSpace(eventId))
        {
            eventId = AppendMemoryEvent(envelope);
        }

        envelope.EventId = eventId;
        snapshot.LastEventId = eventId;
        snapshot.ReplayAvailable = true;
        envelope.Snapshot.LastEventId = eventId;
        envelope.Snapshot.ReplayAvailable = true;

        lock (_snapshotLock)
        {
            _snapshot.LastEventId = eventId;
            _snapshot.ReplayAvailable = true;
        }

        await TryWriteRedisSnapshotAsync(envelope.Snapshot, ct);
        await BroadcastSignalRAsync(envelope, ct);
    }

    private string AppendMemoryEvent(LiveRealtimeEventEnvelope envelope)
    {
        lock (_eventsLock)
        {
            envelope.EventId = Interlocked.Increment(ref _memorySequence).ToString();
            _memoryReplay.Add(envelope.Clone());
            if (_memoryReplay.Count > 2000)
            {
                _memoryReplay.RemoveRange(0, _memoryReplay.Count - 2000);
            }
            return envelope.EventId;
        }
    }

    private async Task<string?> TryAppendRedisEventAsync(LiveRealtimeEventEnvelope envelope, CancellationToken ct)
    {
        try
        {
            var db = _redis.GetDatabase();
            var json = JsonSerializer.Serialize(envelope, JsonOptions);
            var id = await db.StreamAddAsync(StreamKey, new[]
            {
                new NameValueEntry("type", envelope.Type),
                new NameValueEntry("runId", envelope.RunId?.ToString() ?? string.Empty),
                new NameValueEntry("lineId", envelope.LineId ?? string.Empty),
                new NameValueEntry("json", json)
            }, maxLength: 2000, useApproximateMaxLength: true);
            return id.ToString();
        }
        catch (Exception ex) when (ex is RedisException or ObjectDisposedException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Redis live replay append failed; using in-memory live replay fallback for this API instance.");
            return null;
        }
    }

    private async Task<IReadOnlyList<LiveRealtimeEventEnvelope>?> TryReadRedisEventsAsync(string afterEventId, int count, CancellationToken ct)
    {
        try
        {
            var db = _redis.GetDatabase();
            var entries = await db.StreamReadAsync(StreamKey, afterEventId, count);
            return entries
                .Select(entry =>
                {
                    var json = entry.Values.FirstOrDefault(v => v.Name == "json").Value.ToString();
                    if (string.IsNullOrWhiteSpace(json)) return null;
                    var envelope = JsonSerializer.Deserialize<LiveRealtimeEventEnvelope>(json, JsonOptions);
                    if (envelope is null) return null;
                    envelope.EventId = entry.Id.ToString();
                    if (envelope.Snapshot is not null)
                    {
                        envelope.Snapshot.LastEventId = envelope.EventId;
                        envelope.Snapshot.ReplayAvailable = true;
                    }
                    return envelope;
                })
                .Where(x => x is not null)
                .Select(x => x!)
                .ToList();
        }
        catch (Exception ex) when (ex is RedisException or ObjectDisposedException or InvalidOperationException or JsonException)
        {
            _logger.LogWarning(ex, "Redis live replay read failed; using in-memory replay fallback for this API instance.");
            return null;
        }
    }

    private async Task<LiveRealtimeSnapshot?> TryReadRedisSnapshotAsync(CancellationToken ct)
    {
        try
        {
            var db = _redis.GetDatabase();
            var value = await db.StringGetAsync(SnapshotKey);
            if (!value.HasValue) return null;
            var snapshot = JsonSerializer.Deserialize<LiveRealtimeSnapshot>(value.ToString(), JsonOptions);
            if (snapshot is null) return null;
            snapshot.ReplayAvailable = true;
            return snapshot;
        }
        catch (Exception ex) when (ex is RedisException or ObjectDisposedException or InvalidOperationException or JsonException)
        {
            _logger.LogWarning(ex, "Redis live snapshot read failed; using in-memory snapshot fallback for this API instance.");
            return null;
        }
    }

    private async Task TryWriteRedisSnapshotAsync(LiveRealtimeSnapshot snapshot, CancellationToken ct)
    {
        try
        {
            var db = _redis.GetDatabase();
            await db.StringSetAsync(SnapshotKey, JsonSerializer.Serialize(snapshot, JsonOptions), SnapshotTtl);
        }
        catch (Exception ex) when (ex is RedisException or ObjectDisposedException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Redis live snapshot write failed; in-memory snapshot remains available only on this API instance.");
        }
    }

    private async Task BroadcastSignalRAsync(LiveRealtimeEventEnvelope envelope, CancellationToken ct)
    {
        try
        {
            var group = LiveHubGroups.ForLine(envelope.LineId);
            await _hub.Clients.Group(group).SendAsync("liveEvent", envelope, ct);
            if (!string.Equals(group, LiveHubGroups.DefaultLine, StringComparison.OrdinalIgnoreCase))
            {
                await _hub.Clients.Group(LiveHubGroups.DefaultLine).SendAsync("liveEvent", envelope, ct);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            _logger.LogDebug(ex, "SignalR live broadcast skipped.");
        }
    }

    private static bool IsAfterMemoryEvent(string eventId, string? afterEventId)
    {
        if (string.IsNullOrWhiteSpace(afterEventId)) return true;
        if (!long.TryParse(eventId, out var id)) return true;
        if (!long.TryParse(afterEventId, out var after)) return true;
        return id > after;
    }
}

public sealed class LiveRealtimeEventEnvelope
{
    public string EventId { get; set; } = string.Empty;
    public string Type { get; set; } = "snapshot";
    public string Reason { get; set; } = string.Empty;
    public DateTime TsUtc { get; set; }
    public Guid? RunId { get; set; }
    public string? LineId { get; set; }
    public LiveRealtimeSnapshot Snapshot { get; set; } = new();

    public LiveRealtimeEventEnvelope Clone() => new()
    {
        EventId = EventId,
        Type = Type,
        Reason = Reason,
        TsUtc = TsUtc,
        RunId = RunId,
        LineId = LineId,
        Snapshot = Snapshot.Clone()
    };
}

public sealed class LiveRealtimeSnapshot
{
    public bool Running { get; set; }
    public Guid? RunId { get; set; }
    public string? LineId { get; set; }
    public string? Status { get; set; }
    public DateTime? ProductionEndUtc { get; set; }
    public DateTime? LastOperationalEventUtc { get; set; }
    public DateTime GeneratedAtUtc { get; set; }
    public string? LastEventId { get; set; }
    public bool ReplayAvailable { get; set; }
    public string Source { get; set; } = "live-state";
    public LiveRunDto? Run { get; set; }
    public LiveVisSummary Vis { get; set; } = new();
    public List<LiveDefectDto> Defects { get; set; } = new();
    public List<LivePromptDto> Prompts { get; set; } = new();
    public List<LiveAlertDto> Alerts { get; set; } = new();
    public Dictionary<string, LivePointSnapshot> Points { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public LiveTelemetrySnapshotDto? TelemetrySnapshot { get; set; }

    public LiveRealtimeSnapshot Clone() => new()
    {
        Running = Running,
        RunId = RunId,
        LineId = LineId,
        Status = Status,
        ProductionEndUtc = ProductionEndUtc,
        LastOperationalEventUtc = LastOperationalEventUtc,
        GeneratedAtUtc = GeneratedAtUtc,
        LastEventId = LastEventId,
        ReplayAvailable = ReplayAvailable,
        Source = Source,
        Run = Run?.Clone(),
        Vis = Vis.Clone(),
        Defects = Defects.Select(x => x.Clone()).ToList(),
        Prompts = Prompts.Select(x => x.Clone()).ToList(),
        Alerts = Alerts.Select(x => x.Clone()).ToList(),
        Points = Points.ToDictionary(x => x.Key, x => x.Value.Clone(), StringComparer.OrdinalIgnoreCase),
        TelemetrySnapshot = TelemetrySnapshot?.Clone()
    };
}

public sealed class LiveRunDto
{
    public Guid RunId { get; set; }
    public DateTime StartUtc { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? ProductionEndUtc { get; set; }
    public DateTime? GreyZoneStartUtc { get; set; }
    public DateTime? GreyZoneEndUtc { get; set; }
    public ProductDto? Product { get; set; }
    public List<BatchDto> Batches { get; set; } = new();

    public static LiveRunDto From(Run run, Product? product, IEnumerable<Batch>? batches) => new()
    {
        RunId = run.Id,
        StartUtc = run.StartUtc,
        Status = run.Status.ToString(),
        ProductionEndUtc = run.ProductionEndUtc,
        GreyZoneStartUtc = run.GreyZoneStartUtc,
        GreyZoneEndUtc = run.GreyZoneEndUtc,
        Product = product is not null ? ProductDto.From(product) : run.Product is not null ? ProductDto.From(run.Product) : null,
        Batches = (batches ?? Enumerable.Empty<Batch>()).OrderBy(x => x.BatchNumber).Select(BatchDto.From).ToList()
    };

    public LiveRunDto Clone() => new()
    {
        RunId = RunId,
        StartUtc = StartUtc,
        Status = Status,
        ProductionEndUtc = ProductionEndUtc,
        GreyZoneStartUtc = GreyZoneStartUtc,
        GreyZoneEndUtc = GreyZoneEndUtc,
        Product = Product?.Clone(),
        Batches = Batches.Select(x => x.Clone()).ToList()
    };
}

public sealed class ProductDto
{
    public Guid ProductId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public static ProductDto From(Product product) => new() { ProductId = product.Id, Code = product.Code, Name = product.Name };
    public ProductDto Clone() => new() { ProductId = ProductId, Code = Code, Name = Name };
}

public sealed class BatchDto
{
    public Guid Id { get; set; }
    public int BatchNumber { get; set; }
    public BatchStatus Status { get; set; }
    public BatchDisposition Disposition { get; set; }
    public DateTime? MixedAtUtc { get; set; }
    public DateTime? AddedToLineAtUtc { get; set; }
    public int? ProofingActualMinutes { get; set; }

    public static BatchDto From(Batch batch) => new()
    {
        Id = batch.Id,
        BatchNumber = batch.BatchNumber,
        Status = batch.Status,
        Disposition = batch.Disposition,
        MixedAtUtc = batch.MixedAtUtc,
        AddedToLineAtUtc = batch.AddedToLineAtUtc,
        ProofingActualMinutes = batch.ProofingActualMinutes
    };

    public BatchDto Clone() => new()
    {
        Id = Id,
        BatchNumber = BatchNumber,
        Status = Status,
        Disposition = Disposition,
        MixedAtUtc = MixedAtUtc,
        AddedToLineAtUtc = AddedToLineAtUtc,
        ProofingActualMinutes = ProofingActualMinutes
    };
}

public sealed class LiveVisSummary
{
    public int Total { get; set; }
    public int Defects { get; set; }
    public int Good { get; set; }
    public decimal DefectRate { get; set; }

    public LiveVisSummary Clone() => new() { Total = Total, Defects = Defects, Good = Good, DefectRate = DefectRate };
}

public sealed class LivePointSnapshot
{
    public bool Running { get; set; }
    public Guid? RunId { get; set; }
    public string Point { get; set; } = string.Empty;
    public int? RowIndex { get; set; }
    public DateTime? LastUpdatedUtc { get; set; }
    public List<LivePieceDto> Pieces { get; set; } = new();

    public LivePointSnapshot Clone() => new()
    {
        Running = Running,
        RunId = RunId,
        Point = Point,
        RowIndex = RowIndex,
        LastUpdatedUtc = LastUpdatedUtc,
        Pieces = Pieces.Select(x => x.Clone()).ToList()
    };
}

public sealed class LivePieceDto
{
    public string? PieceUid { get; set; }
    public int? RowIndex { get; set; }
    public int? PosInRow { get; set; }
    public int? PieceSeqIndex { get; set; }
    public decimal WidthMm { get; set; }
    public decimal LengthMm { get; set; }
    public decimal HeightMm { get; set; }
    public decimal VolumeMm3 { get; set; }
    public decimal EstimatedWeightG { get; set; }
    public decimal? DoughTemperatureC { get; set; }
    public WeightConfidence WeightConfidence { get; set; }
    public string? CohortId { get; set; }
    public DateTime TsUtc { get; set; }

    public static LivePieceDto From(MeasurementEvent e) => new()
    {
        PieceUid = e.PieceUid,
        RowIndex = e.RowIndex,
        PosInRow = e.PosInRow,
        PieceSeqIndex = e.PieceSeqIndex,
        WidthMm = e.WidthMm,
        LengthMm = e.LengthMm,
        HeightMm = e.HeightMm,
        VolumeMm3 = e.VolumeMm3,
        EstimatedWeightG = e.EstimatedWeightG,
        DoughTemperatureC = e.DoughTemperatureC,
        WeightConfidence = e.WeightConfidence,
        CohortId = e.CohortId,
        TsUtc = e.TsUtc
    };

    public LivePieceDto Clone() => (LivePieceDto)MemberwiseClone();
}

public sealed class LiveDefectDto
{
    public Guid Id { get; set; }
    public DateTime TsUtc { get; set; }
    public string? DefectType { get; set; }
    public decimal Confidence { get; set; }
    public string? ImageTokenId { get; set; }

    public static LiveDefectDto From(VisualDefectEvent e) => new()
    {
        Id = e.Id,
        TsUtc = e.TsUtc,
        DefectType = e.DefectType,
        Confidence = e.Confidence,
        ImageTokenId = e.ImageTokenId
    };

    public LiveDefectDto Clone() => (LiveDefectDto)MemberwiseClone();
}

public sealed class LivePromptDto
{
    public Guid Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public DateTime TriggeredAtUtc { get; set; }
    public int ThresholdSec { get; set; }
    public string? PayloadJson { get; set; }

    public static LivePromptDto From(OperatorPrompt prompt) => new()
    {
        Id = prompt.Id,
        Type = prompt.Type,
        TriggeredAtUtc = prompt.TriggeredAtUtc,
        ThresholdSec = prompt.ThresholdSec,
        PayloadJson = prompt.PayloadJson
    };

    public LivePromptDto Clone() => (LivePromptDto)MemberwiseClone();
}

public sealed class LiveAlertDto
{
    public Guid Id { get; set; }
    public Guid? RunId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime TriggeredAtUtc { get; set; }
    public DateTime? SnoozedUntilUtc { get; set; }

    public static LiveAlertDto From(Alert alert) => new()
    {
        Id = alert.Id,
        RunId = alert.RunId,
        Type = alert.Type,
        Title = alert.Title,
        Message = alert.Message,
        Severity = alert.Severity.ToString(),
        Status = alert.Status.ToString(),
        TriggeredAtUtc = alert.TriggeredAtUtc,
        SnoozedUntilUtc = alert.SnoozedUntilUtc
    };

    public LiveAlertDto Clone() => (LiveAlertDto)MemberwiseClone();
}

public sealed class LiveTelemetrySnapshotDto
{
    public bool Running { get; set; }
    public Guid RunId { get; set; }
    public ProductDto? Product { get; set; }
    public ProcessTelemetryDto? Telemetry { get; set; }
    public PackagingSnapshotDto? Packaging { get; set; }

    public LiveTelemetrySnapshotDto Clone() => new()
    {
        Running = Running,
        RunId = RunId,
        Product = Product?.Clone(),
        Telemetry = Telemetry?.Clone(),
        Packaging = Packaging?.Clone()
    };
}

public sealed class ProcessTelemetryDto
{
    public DateTime TsUtc { get; set; }
    public decimal? ProoferTemperatureC { get; set; }
    public decimal? ProoferTimeMinutes { get; set; }
    public decimal? LineSpeedMps { get; set; }
    public decimal? ProductsPerHour { get; set; }
    public decimal? OvenZone1TemperatureC { get; set; }
    public decimal? OvenZone2TemperatureC { get; set; }
    public decimal? OvenZone3TemperatureC { get; set; }
    public decimal? OvenZone4TemperatureC { get; set; }
    public decimal? CoolerTemperatureC { get; set; }
    public decimal? FreezerTemperatureC { get; set; }
    public decimal? AmbientTemperatureC { get; set; }
    public decimal? AmbientHumidityPct { get; set; }
    public string? SourceDeviceId { get; set; }

    public static ProcessTelemetryDto From(LineTelemetryEvent e) => new()
    {
        TsUtc = e.TsUtc,
        ProoferTemperatureC = e.ProoferTemperatureC,
        ProoferTimeMinutes = e.ProoferTimeMinutes,
        LineSpeedMps = e.LineSpeedMps,
        ProductsPerHour = e.ProductsPerHour,
        OvenZone1TemperatureC = e.OvenZone1TemperatureC,
        OvenZone2TemperatureC = e.OvenZone2TemperatureC,
        OvenZone3TemperatureC = e.OvenZone3TemperatureC,
        OvenZone4TemperatureC = e.OvenZone4TemperatureC,
        CoolerTemperatureC = e.CoolerTemperatureC,
        FreezerTemperatureC = e.FreezerTemperatureC,
        AmbientTemperatureC = e.AmbientTemperatureC,
        AmbientHumidityPct = e.AmbientHumidityPct,
        SourceDeviceId = e.SourceDeviceId
    };

    public ProcessTelemetryDto Clone() => (ProcessTelemetryDto)MemberwiseClone();
}

public sealed class PackagingSnapshotDto
{
    public PackagingLoadDto? LastLoad { get; set; }
    public decimal? AvgProductsLast20 { get; set; }
    public int LoadSampleCount { get; set; }
    public decimal? AvgWeightLast20G { get; set; }
    public int WeightSampleCount { get; set; }
    public List<int> ProductsLast20 { get; set; } = new();
    public List<decimal> WeightLast20 { get; set; } = new();

    public PackagingSnapshotDto Clone() => new()
    {
        LastLoad = LastLoad?.Clone(),
        AvgProductsLast20 = AvgProductsLast20,
        LoadSampleCount = LoadSampleCount,
        AvgWeightLast20G = AvgWeightLast20G,
        WeightSampleCount = WeightSampleCount,
        ProductsLast20 = ProductsLast20.ToList(),
        WeightLast20 = WeightLast20.ToList()
    };
}

public sealed class PackagingLoadDto
{
    public DateTime TsUtc { get; set; }
    public int ProductsInBox { get; set; }
    public int TargetProductsInBox { get; set; }
    public string? SourceDeviceId { get; set; }

    public static PackagingLoadDto From(PackagingLoadEvent e) => new()
    {
        TsUtc = e.TsUtc,
        ProductsInBox = e.ProductsInBox,
        TargetProductsInBox = e.TargetProductsInBox,
        SourceDeviceId = e.SourceDeviceId
    };

    public PackagingLoadDto Clone() => (PackagingLoadDto)MemberwiseClone();
}

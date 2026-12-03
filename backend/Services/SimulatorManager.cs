using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

public class SimulatorManager
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IVisImageCache _imgCache;
    private readonly IConfiguration _cfg;
    private readonly ILiveRealtimeService _live;
    private readonly ILogger<SimulatorManager> _logger;

    private readonly object _lock = new();
    private CancellationTokenSource? _cts;
    private Task? _task;
    private bool _isRunning;
    private Guid? _currentRunId;
    private DateTime? _lastEventUtc;
    private long _lastSequence;
    private long _droppedFrameCount;
    private int _pendingMeasurementCount;
    private int _pendingVisualCount;
    private string _statusMessage = "Simulator stopped.";

    public bool IsRunning
    {
        get { lock (_lock) return _isRunning; }
    }

    public Guid? CurrentRunId
    {
        get { lock (_lock) return _currentRunId; }
    }

    public (bool running, Guid? runId) Status()
    {
        lock (_lock) return (_isRunning, _currentRunId);
    }

    public AcquisitionSourceHealth GetAcquisitionHealth()
    {
        lock (_lock)
        {
            var bufferCapacity = Math.Clamp(_cfg.GetValue<int?>("Acquisition:SimulatorBufferCapacity") ?? 1000, 1, 100000);
            var buffered = Math.Max(0, _pendingMeasurementCount) + Math.Max(0, _pendingVisualCount);
            var details = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["runId"] = _currentRunId?.ToString() ?? string.Empty,
                ["pendingMeasurements"] = _pendingMeasurementCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["pendingVisualDefects"] = _pendingVisualCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["adapter"] = "simulator"
            };

            return new AcquisitionSourceHealth(
                SimulatorAcquisitionSource.SourceId,
                _isRunning ? AcquisitionSourceState.Running : AcquisitionSourceState.Stopped,
                DateTime.UtcNow,
                _lastEventUtc,
                _lastSequence > 0 ? _lastSequence : null,
                _droppedFrameCount,
                buffered,
                bufferCapacity,
                _statusMessage,
                details);
        }
    }

    public SimulatorManager(IServiceScopeFactory scopeFactory, IVisImageCache imgCache, IConfiguration cfg, ILiveRealtimeService live, ILogger<SimulatorManager> logger)
    {
        _scopeFactory = scopeFactory;
        _imgCache = imgCache;
        _cfg = cfg;
        _live = live;
        _logger = logger;
    }

    public async Task<(bool ok, string message, Guid? runId)> StartAsync(Guid productId, string startedBy)
    {
        CancellationTokenSource cts;
        lock (_lock)
        {
            if (_isRunning) return (false, "Simulator already running", _currentRunId);
            _isRunning = true;
            _statusMessage = "Simulator acquisition source is starting.";
            _cts = new CancellationTokenSource();
            cts = _cts;
        }

        Guid? startedRunId = null;

        // Create run + first batch
        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.FirstOrDefaultAsync(x => x.Id == productId);
            if (product is null)
            {
                StopInternal();
                return (false, "Product not found", null);
            }

            var run = new Run
            {
                ProductId = product.Id,
                StartUtc = DateTime.UtcNow,
                Status = RunStatus.Running,
                CreatedBy = startedBy,
                Source = "sim"
            };
            db.Runs.Add(run);
            var batch = new Batch
            {
                RunId = run.Id,
                BatchNumber = 1,
                MixedAtUtc = DateTime.UtcNow.AddMinutes(-50),
                AddedToLineAtUtc = DateTime.UtcNow,
                Status = BatchStatus.OnLine,
                CreatedBy = startedBy,
                Source = "sim"
            };
            batch.ProofingActualMinutes = 50;
            db.Batches.Add(batch);

            await db.SaveChangesAsync();
            await _live.PublishRunAsync(run, product, new[] { batch }, "simulator_run_started");

            startedRunId = run.Id;
            lock (_lock)
            {
                _currentRunId = run.Id;
            }
        }

        var task = Task.Run(() => LoopAsync(cts.Token), cts.Token);
        lock (_lock)
        {
            _task = task;
        }
        return (true, "Simulator started", startedRunId);
    }

    public (bool ok, string message) Stop(string stoppedBy)
    {
        lock (_lock)
        {
            if (!_isRunning) return (false, "Simulator not running");
            _statusMessage = $"Simulator acquisition source is stopping by request from {stoppedBy}.";
            _cts?.Cancel();
        }
        return (true, "Stopping simulator");
    }

    private void StopInternal()
    {
        lock (_lock)
        {
            _isRunning = false;
            _cts?.Cancel();
            _cts = null;
            _task = null;
            _currentRunId = null;
            _pendingMeasurementCount = 0;
            _pendingVisualCount = 0;
            _statusMessage = "Simulator acquisition source stopped.";
        }
    }

    private void RecordAcquisitionEvent(DateTime eventUtc, string statusMessage, int? pendingMeasurementCount = null, int? pendingVisualCount = null)
    {
        lock (_lock)
        {
            _lastEventUtc = !_lastEventUtc.HasValue || eventUtc > _lastEventUtc.Value ? eventUtc : _lastEventUtc;
            _lastSequence++;
            if (pendingMeasurementCount.HasValue) _pendingMeasurementCount = Math.Max(0, pendingMeasurementCount.Value);
            if (pendingVisualCount.HasValue) _pendingVisualCount = Math.Max(0, pendingVisualCount.Value);
            _statusMessage = statusMessage;
        }
    }

    private void RecordPendingCounts(int pendingMeasurementCount, int pendingVisualCount)
    {
        lock (_lock)
        {
            _pendingMeasurementCount = Math.Max(0, pendingMeasurementCount);
            _pendingVisualCount = Math.Max(0, pendingVisualCount);
        }
    }

    private void RecordAcquisitionFault(Exception exception)
    {
        lock (_lock)
        {
            _statusMessage = $"Simulator acquisition source faulted: {exception.GetType().Name}.";
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        var rnd = new Random();
        var ttl = _cfg.GetValue<int>("Vis:ImageTtlSeconds", 120);
        var simOptions = _cfg.GetSection("DemoSimulator").Get<DemoSimulatorOptions>() ?? new DemoSimulatorOptions();
        var piecesPerRowConfigured = Math.Clamp(simOptions.PiecesPerRow, 1, 24);
        var loopDelaySeconds = Math.Clamp(simOptions.LoopDelaySeconds, 1, 30);
        var stopEveryMinutes = Math.Clamp(simOptions.StopEveryMinutes, 1, 120);
        var stopDurationSeconds = Math.Clamp(simOptions.StopDurationSeconds, 5, 600);
        var processAlertEveryMinutes = Math.Clamp(simOptions.ProcessAlertEveryMinutes, 1, 120);
        var processAlertDurationSeconds = Math.Clamp(simOptions.ProcessAlertDurationSeconds, 5, 600);
        var p2DelaySeconds = Math.Clamp(simOptions.P2DelaySeconds, 5, 600);
        var normalDefectRate = Math.Clamp(simOptions.NormalDefectRatePct / 100m, 0m, 0.50m);
        var defectSpikeRate = Math.Clamp(simOptions.DefectSpikeRatePct / 100m, normalDefectRate, 0.80m);
        var defectSpikeEveryMinutes = Math.Clamp(simOptions.DefectSpikeEveryMinutes, 1, 240);
        var defectSpikeDurationSeconds = Math.Clamp(simOptions.DefectSpikeDurationSeconds, 5, 600);

        // Pending events so P2/VIS/P3 do NOT appear immediately.
        // This keeps the demo behavior closer to reality (P2 and downstream points arrive later).
        var pendingMeasurements = new List<MeasurementEvent>();
        var pendingVis = new List<VisualDefectEvent>();

        // Load mock images once
        var imageFiles = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "defect_burn.png"),
            Path.Combine(AppContext.BaseDirectory, "Assets", "defect_shape.png"),
            Path.Combine(AppContext.BaseDirectory, "Assets", "defect_crack.png")
        };
        var images = imageFiles
            .Where(File.Exists)
            .Select(File.ReadAllBytes)
            .ToArray();

        int rowIndex = 0;
        int pieceSeq = 0;
        DateTime? stopUntilUtc = null;
        DateTime nextScheduledStopUtc = DateTime.UtcNow.AddMinutes(stopEveryMinutes);
        DateTime nextPackagingUtc = DateTime.UtcNow;
        DateTime nextProcessLimitAlertUtc = DateTime.UtcNow.AddMinutes(1);
        DateTime nextDefectSpikeUtc = DateTime.UtcNow.AddMinutes(defectSpikeEveryMinutes);
        DateTime? defectSpikeUntilUtc = null;
        DateTime? processLimitAlertUntilUtc = null;
        int processLimitAlertIndex = -1;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var currentRunId = CurrentRunId;
                if (currentRunId is null)
                {
                    await Task.Delay(500, ct);
                    continue;
                }

                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var run = await db.Runs.FirstAsync(x => x.Id == currentRunId.Value, ct);
                if (run.Status != RunStatus.Running)
                {
                    await Task.Delay(1000, ct);
                    continue;
                }

                // Drift + stops (basic)
                var now = DateTime.UtcNow;

                // Flush any due scheduled events first.
                // (Note: we intentionally keep this simple and time-based for the demo.)
                var dueMeasurements = new List<MeasurementEvent>();
                var dueVisualEvents = new List<VisualDefectEvent>();
                if (pendingMeasurements.Count > 0)
                {
                    dueMeasurements = pendingMeasurements.Where(x => x.TsUtc <= now).ToList();
                    if (dueMeasurements.Count > 0)
                    {
                        db.MeasurementEvents.AddRange(dueMeasurements);
                        pendingMeasurements.RemoveAll(x => x.TsUtc <= now);
                    }
                }

                if (pendingVis.Count > 0)
                {
                    dueVisualEvents = pendingVis.Where(x => x.TsUtc <= now).ToList();
                    if (dueVisualEvents.Count > 0)
                    {
                        db.VisualDefectEvents.AddRange(dueVisualEvents);
                        pendingVis.RemoveAll(x => x.TsUtc <= now);
                    }
                }

                RecordPendingCounts(pendingMeasurements.Count, pendingVis.Count);

                // Demo stop policy: by default one controlled stoppage every 5 minutes.
                // Tune with DemoSimulator:StopEveryMinutes and DemoSimulator:StopDurationSeconds.
                if (stopUntilUtc is null && now >= nextScheduledStopUtc)
                {
                    stopUntilUtc = now.AddSeconds(stopDurationSeconds);
                    nextScheduledStopUtc = now.AddMinutes(stopEveryMinutes);
                }

                var inStop = stopUntilUtc.HasValue && now < stopUntilUtc.Value;
                if (stopUntilUtc.HasValue && now >= stopUntilUtc.Value)
                    stopUntilUtc = null;

                if (inStop)
                {
                    // Emit stopped encoders, no pieces
                    for (int seg = 1; seg <= 4; seg++)
                    {
                        db.EncoderEvents.Add(new EncoderEvent
                        {
                            RunId = run.Id,
                            SegmentId = seg,
                            TsUtc = now,
                            SpeedMps = 0m,
                            IsStopped = true,
                            CreatedBy = "sim",
                            Source = "sim"
                        });
                    }
                    await db.SaveChangesAsync(ct);
                    if (dueMeasurements.Count > 0)
                        await _live.PublishMeasurementsAsync(dueMeasurements, ct);
                    if (dueVisualEvents.Count > 0)
                        await _live.PublishVisualDefectsAsync(dueVisualEvents, ct);
                    RecordAcquisitionEvent(
                        now,
                        "Simulator acquisition source is running; line stop is active and encoder events are publishing.",
                        pendingMeasurements.Count,
                        pendingVis.Count);
                    await Task.Delay(1000, ct);
                    continue;
                }

                if (processLimitAlertUntilUtc.HasValue && now >= processLimitAlertUntilUtc.Value)
                    processLimitAlertUntilUtc = null;

                if (now >= nextProcessLimitAlertUtc)
                {
                    processLimitAlertIndex = (processLimitAlertIndex + 1) % 10;
                    processLimitAlertUntilUtc = now.AddSeconds(processAlertDurationSeconds);
                    nextProcessLimitAlertUtc = now.AddMinutes(processAlertEveryMinutes);
                }

                var processLimitAlertActive = processLimitAlertUntilUtc.HasValue && now < processLimitAlertUntilUtc.Value;

                if (defectSpikeUntilUtc.HasValue && now >= defectSpikeUntilUtc.Value)
                    defectSpikeUntilUtc = null;
                if (defectSpikeUntilUtc is null && now >= nextDefectSpikeUtc)
                {
                    defectSpikeUntilUtc = now.AddSeconds(defectSpikeDurationSeconds);
                    nextDefectSpikeUtc = now.AddMinutes(defectSpikeEveryMinutes);
                }
                var defectSpikeActive = defectSpikeUntilUtc.HasValue && now < defectSpikeUntilUtc.Value;

                // Generate one row P1/P2
                rowIndex++;
                var piecesInRow = piecesPerRowConfigured; // tune in DemoSimulator:PiecesPerRow

                // Read segment configuration (distance) once per loop
                var segs = await db.ProductSegments.AsNoTracking()
                    .Where(x => x.ProductId == run.ProductId)
                    .ToListAsync(ct);
                decimal Len(int id) => segs.FirstOrDefault(s => s.SegmentId == id)?.LengthM ?? 10m;

                // Encoder events (simple but consistent): choose speeds now; these drive arrival times
                var segSpeed = new Dictionary<int, decimal>();
                for (int seg = 1; seg <= 4; seg++)
                {
                    var speed = 0.75m + (decimal)(rnd.NextDouble() * 0.2);
                    segSpeed[seg] = speed;
                    db.EncoderEvents.Add(new EncoderEvent
                    {
                        RunId = run.Id,
                        SegmentId = seg,
                        TsUtc = now,
                        SpeedMps = speed,
                        IsStopped = speed < 0.05m,
                        CreatedBy = "sim",
                        Source = "sim"
                    });
                }

                int TravelSec(params int[] segIds)
                {
                    decimal total = 0m;
                    foreach (var sid in segIds)
                    {
                        var v = segSpeed.TryGetValue(sid, out var sp) ? sp : 0.8m;
                        if (v < 0.05m) v = 0.8m;
                        var len = Len(sid);
                        total += len / v;
                    }
                    return (int)Math.Round(total);
                }

                var tsP1 = now;
                var tsP2 = now.AddSeconds(p2DelaySeconds);
                var tsVisBase = tsP2.AddSeconds(TravelSec(2, 3));

                // Get density defaults (fallback 0.6)
                var product = await db.Products.AsNoTracking().FirstAsync(x => x.Id == run.ProductId, ct);
                var productProfile = simOptions.GetProfile(product.Code);
                var density = await db.ProductDensityDefaults.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == run.ProductId, ct);
                var dP1 = density?.DensityP1_GPerCm3 ?? 0.75m;
                var dP2 = density?.DensityP2_GPerCm3 ?? 0.60m;
                var dP3 = density?.DensityP3_GPerCm3 ?? 0.55m;
                var limits = await db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == run.ProductId, ct);
                var visTtlSeconds = Math.Clamp(limits?.VisTtlOverrideSeconds ?? ttl, 15, 3600);

                var prooferTemp = StableValue(rnd, Target(limits?.ProoferTemperatureTargetC, limits?.ProoferTemperatureMinC, limits?.ProoferTemperatureMaxC, 37m), 0.08m);
                var prooferTime = StableValue(rnd, Target(limits?.ProoferTimeTargetMinutes, limits?.ProoferTimeMinMinutes, limits?.ProoferTimeMaxMinutes, 52m), 0.18m);
                var processSpeed = StableValue(rnd, Target(limits?.LineSpeedTargetMps, limits?.LineSpeedMinMps, limits?.LineSpeedMaxMps, product.TargetSpeedDefaultMps ?? 0.82m), 0.008m);
                var productsPerHour = StableValue(rnd, Target(limits?.ProductsPerHourTarget, limits?.ProductsPerHourMin, limits?.ProductsPerHourMax, 7000m), 18m);
                var ovenZone1 = StableValue(rnd, Target(limits?.OvenZone1TemperatureTargetC, limits?.OvenZone1TemperatureMinC, limits?.OvenZone1TemperatureMaxC, 183m), 0.16m);
                var ovenZone2 = StableValue(rnd, Target(limits?.OvenZone2TemperatureTargetC, limits?.OvenZone2TemperatureMinC, limits?.OvenZone2TemperatureMaxC, 196m), 0.16m);
                var ovenZone3 = StableValue(rnd, Target(limits?.OvenZone3TemperatureTargetC, limits?.OvenZone3TemperatureMinC, limits?.OvenZone3TemperatureMaxC, 211m), 0.16m);
                var ovenZone4 = StableValue(rnd, Target(limits?.OvenZone4TemperatureTargetC, limits?.OvenZone4TemperatureMinC, limits?.OvenZone4TemperatureMaxC, 205m), 0.16m);
                var coolerTemp = StableValue(rnd, Target(limits?.CoolerTemperatureTargetC, limits?.CoolerTemperatureMinC, limits?.CoolerTemperatureMaxC, 5m), 0.06m);
                var freezerTemp = StableValue(rnd, Target(limits?.FreezerTemperatureTargetC, limits?.FreezerTemperatureMinC, limits?.FreezerTemperatureMaxC, -19m), 0.08m);
                var ambientTemp = StableValue(rnd, 22m, 0.05m);
                var ambientHumidity = StableValue(rnd, 58m, 0.18m);
                var doughTempP1 = StableValue(rnd, 25m, 0.06m);
                var doughTempP2 = doughTempP1 + StableValue(rnd, 1.2m, 0.04m);

                if (processLimitAlertActive)
                {
                    switch (processLimitAlertIndex)
                    {
                        case 0: prooferTemp = Above(limits?.ProoferTemperatureMaxC, prooferTemp, 0.50m); break;
                        case 1: prooferTime = Above(limits?.ProoferTimeMaxMinutes, prooferTime, 2.00m); break;
                        case 2: processSpeed = Above(limits?.LineSpeedMaxMps, processSpeed, 0.03m); break;
                        case 3: productsPerHour = Above(limits?.ProductsPerHourMax, productsPerHour, 220m); break;
                        case 4: ovenZone1 = Above(limits?.OvenZone1TemperatureMaxC, ovenZone1, 1.50m); break;
                        case 5: ovenZone2 = Above(limits?.OvenZone2TemperatureMaxC, ovenZone2, 1.50m); break;
                        case 6: ovenZone3 = Above(limits?.OvenZone3TemperatureMaxC, ovenZone3, 1.50m); break;
                        case 7: ovenZone4 = Above(limits?.OvenZone4TemperatureMaxC, ovenZone4, 1.50m); break;
                        case 8: coolerTemp = Above(limits?.CoolerTemperatureMaxC, coolerTemp, 1.00m); break;
                        default: freezerTemp = Above(limits?.FreezerTemperatureMaxC, freezerTemp, 1.00m); break;
                    }
                }

                var telemetryEvent = new LineTelemetryEvent
                {
                    RunId = run.Id,
                    TsUtc = now,
                    ProoferTemperatureC = prooferTemp,
                    ProoferTimeMinutes = prooferTime,
                    LineSpeedMps = processSpeed,
                    ProductsPerHour = productsPerHour,
                    OvenZone1TemperatureC = ovenZone1,
                    OvenZone2TemperatureC = ovenZone2,
                    OvenZone3TemperatureC = ovenZone3,
                    OvenZone4TemperatureC = ovenZone4,
                    CoolerTemperatureC = coolerTemp,
                    FreezerTemperatureC = freezerTemp,
                    AmbientTemperatureC = ambientTemp,
                    AmbientHumidityPct = ambientHumidity,
                    SourceDeviceId = processLimitAlertActive ? "sim-process-plc-limit-test" : "sim-process-plc",
                    CreatedBy = "sim",
                    Source = "sim"
                };
                db.LineTelemetryEvents.Add(telemetryEvent);

                PackagingLoadEvent? packagingLoadEvent = null;
                PackagingWeightEvent? packagingWeightEvent = null;

                if (now >= nextPackagingUtc)
                {
                    var targetProducts = (int)Math.Round(Target(limits?.PackProductsPerBoxTarget, limits?.PackProductsPerBoxMin, limits?.PackProductsPerBoxMax, 24m));
                    var productsInBox = Math.Max(0, targetProducts + (rnd.NextDouble() < 0.94 ? 0 : (rnd.NextDouble() < 0.5 ? -1 : 1)));
                    var targetBoxWeight = limits?.PackAverageWeightTargetG
                        ?? (product.NominalUnitWeightG_P3.HasValue && product.NominalUnitWeightG_P3.Value > 0
                            ? product.NominalUnitWeightG_P3.Value * targetProducts
                            : Target(null, limits?.PackAverageWeightMinG, limits?.PackAverageWeightMaxG, 12000m));
                    var boxWeight = StableValue(rnd, targetBoxWeight, Math.Max(8m, targetBoxWeight * 0.0025m));

                    packagingLoadEvent = new PackagingLoadEvent
                    {
                        RunId = run.Id,
                        TsUtc = now,
                        ProductsInBox = productsInBox,
                        TargetProductsInBox = targetProducts,
                        SourceDeviceId = "sim-packaging-counter",
                        CreatedBy = "sim",
                        Source = "sim"
                    };
                    packagingWeightEvent = new PackagingWeightEvent
                    {
                        RunId = run.Id,
                        TsUtc = now.AddMilliseconds(250),
                        WeightG = boxWeight,
                        SourceDeviceId = "sim-box-scale",
                        CreatedBy = "sim",
                        Source = "sim"
                    };
                    db.PackagingLoadEvents.Add(packagingLoadEvent);
                    db.PackagingWeightEvents.Add(packagingWeightEvent);
                    nextPackagingUtc = now.AddSeconds(12);
                }

                var immediateMeasurements = new List<MeasurementEvent>();

                for (int pos = 1; pos <= piecesInRow; pos++)
                {
                    pieceSeq++;
                    // P1 average dimensions are product-specific and configurable in DemoSimulator:Products.
                    var w = StableValue(rnd, productProfile.P1WidthMeanMm, productProfile.P1WidthJitterMm);
                    var l = StableValue(rnd, productProfile.P1LengthMeanMm, productProfile.P1LengthJitterMm);
                    var h1 = StableValue(rnd, productProfile.P1HeightMeanMm, productProfile.P1HeightJitterMm);
                    if (simOptions.DimensionDriftHeightOffsetMm != 0m)
                        h1 += simOptions.DimensionDriftHeightOffsetMm;
                    var vol1 = w * l * h1; // mm^3 approx (box)

                    var ew1 = EstimateWeight(vol1, dP1);

                    var p1 = new MeasurementEvent
                    {
                        RunId = run.Id,
                        Point = PointCode.P1,
                        TsUtc = tsP1,
                        RowIndex = rowIndex,
                        PosInRow = pos,
                        PieceSeqIndex = pieceSeq,
                        WidthMm = w,
                        LengthMm = l,
                        HeightMm = h1,
                        VolumeMm3 = vol1,
                        EstimatedWeightG = ew1,
                        DoughTemperatureC = doughTempP1,
                        WeightConfidence = WeightConfidence.Low,
                        CohortId = tsP1.ToString("yyyyMMddHHmm"),
                        PieceUid = BuildPieceUid(run.Id, "P1", tsP1, pieceSeq),
                        SourceDeviceId = "sim-P1",
                        CreatedBy = "sim",
                        Source = "sim"
                    };

                    // P2 proofing growth: pieces are visibly bigger than P1.
                    var growthW = StableValue(rnd, productProfile.P2WidthScale, productProfile.P2ScaleJitter);
                    var growthL = StableValue(rnd, productProfile.P2LengthScale, productProfile.P2ScaleJitter);
                    var growthH = StableValue(rnd, productProfile.P2HeightScale, productProfile.P2ScaleJitter);
                    var w2 = w * growthW;
                    var l2 = l * growthL;
                    var h2 = h1 * growthH;
                    var vol2 = w2 * l2 * h2;
                    var ew2 = EstimateWeight(vol2, dP2);

                    var p2 = new MeasurementEvent
                    {
                        RunId = run.Id,
                        Point = PointCode.P2,
                        TsUtc = tsP2,
                        RowIndex = rowIndex,
                        PosInRow = pos,
                        PieceSeqIndex = pieceSeq,
                        WidthMm = w2,
                        LengthMm = l2,
                        HeightMm = h2,
                        VolumeMm3 = vol2,
                        EstimatedWeightG = ew2,
                        DoughTemperatureC = doughTempP2,
                        WeightConfidence = WeightConfidence.Low,
                        CohortId = tsP2.ToString("yyyyMMddHHmm"),
                        PieceUid = BuildPieceUid(run.Id, "P2", tsP2, pieceSeq),
                        SourceDeviceId = "sim-P2",
                        CreatedBy = "sim",
                        Source = "sim"
                    };

                    // P1 appears immediately; P2 is scheduled.
                    db.MeasurementEvents.Add(p1);
                    immediateMeasurements.Add(p1);
                    pendingMeasurements.Add(p2);

                    // VIS inspection (camera counts every piece). Defect images use product TTL override when available.
                    var defectRate = defectSpikeActive ? defectSpikeRate : normalDefectRate;
                    var isDef = rnd.NextDouble() < (double)defectRate; // realistic low defect rate, with short demo spikes
                    var defectType = "OK";
                    string? token = null;

                    if (isDef)
                    {
                        // richer defect taxonomy (codes seeded in DefectTypes)
                        var types = new[]
                        {
                            "BURNED","UNDERBAKED","TOO_DARK","TOO_LIGHT","NO_SCORING","UNEVEN_COLOR",
                            "DEFORMED","CRACKED","TORN","COLLAPSED","BURST","FLAT","STUCK","FOREIGN_OBJECT"
                        };
                        defectType = types[rnd.Next(types.Length)];
                        if (images.Length > 0)
                        {
                            token = await _imgCache.StoreAsync(images[rnd.Next(images.Length)], visTtlSeconds);
                        }
                    }

                    var tsVis = tsVisBase.AddMilliseconds(rnd.Next(0, 800));
                    pendingVis.Add(new VisualDefectEvent
                    {
                        RunId = run.Id,
                        TsUtc = tsVis,
                        IsDefect = isDef,
                        DefectType = defectType,
                        Confidence = isDef ? (0.85m + (decimal)rnd.NextDouble() * 0.14m) : (0.97m + (decimal)rnd.NextDouble() * 0.02m),
                        ImageTokenId = token,
                        CohortHintId = tsVis.ToString("yyyyMMddHHmm"),
                        CameraId = "sim-vis-01",
                        ModelVersion = "sim-vision-v1",
                        LightingProfile = "sim-default",
                        ReviewStatus = "UNREVIEWED",
                        PieceSeqIndex = pieceSeq,
                        CreatedBy = "sim",
                        Source = "sim"
                    });

                    // P3 after freeze (shrink slightly)
                    var shrink = StableValue(rnd, productProfile.P3ShrinkScale, productProfile.P3ShrinkJitter);
                    var w3 = w2 * shrink;
                    var l3 = l2 * shrink;
                    var h3 = h2 * shrink;
                    var vol3 = w3 * l3 * h3;
                    var ew3 = EstimateWeight(vol3, dP3);

                    // P3 is time-based from VIS (VIS->P3 minutes is configured per product).
                    var visToP3Min = Math.Clamp(product.VisToP3Minutes ?? productProfile.VisToP3Minutes, 1, 24 * 60);
                    var tsP3 = tsVis.AddMinutes(visToP3Min);

                    pendingMeasurements.Add(new MeasurementEvent
                    {
                        RunId = run.Id,
                        Point = PointCode.P3,
                        TsUtc = tsP3,
                        RowIndex = null,
                        PosInRow = null,
                        PieceSeqIndex = pieceSeq,
                        WidthMm = w3,
                        LengthMm = l3,
                        HeightMm = h3,
                        VolumeMm3 = vol3,
                        EstimatedWeightG = ew3,
                        WeightConfidence = WeightConfidence.Low,
                        CohortId = tsP3.ToString("yyyyMMddHHmm"),
                        PieceUid = BuildPieceUid(run.Id, "P3", tsP3, pieceSeq),
                        SourceDeviceId = "sim-P3",
                        CreatedBy = "sim",
                        Source = "sim"
                    });
                }

                await db.SaveChangesAsync(ct);

                var publishedMeasurements = dueMeasurements.Concat(immediateMeasurements).ToList();
                if (publishedMeasurements.Count > 0)
                    await _live.PublishMeasurementsAsync(publishedMeasurements, ct);
                if (dueVisualEvents.Count > 0)
                    await _live.PublishVisualDefectsAsync(dueVisualEvents, ct);
                await _live.PublishTelemetryAsync(telemetryEvent, product, ct);
                if (packagingLoadEvent is not null)
                    await _live.PublishPackagingLoadAsync(packagingLoadEvent, product, ct);
                if (packagingWeightEvent is not null)
                    await _live.PublishPackagingWeightAsync(packagingWeightEvent, product, ct);

                RecordAcquisitionEvent(
                    now,
                    "Simulator acquisition source is running and publishing live events.",
                    pendingMeasurements.Count,
                    pendingVis.Count);

                await Task.Delay(TimeSpan.FromSeconds(loopDelaySeconds), ct); // demo: configurable row interval
            }
        }
        catch (OperationCanceledException)
        {
            // expected
        }
        catch (Exception ex)
        {
            RecordAcquisitionFault(ex);
            _logger.LogWarning(ex, "Simulator loop failed and will stop.");
        }
        finally
        {
            // Close run if any
            if (CurrentRunId is Guid runId)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var run = await db.Runs.Include(x => x.Product).FirstOrDefaultAsync(x => x.Id == runId);
                    if (run is not null)
                    {
                        run.Status = RunStatus.Stopped;
                        run.EndUtc = DateTime.UtcNow;
                        run.UpdatedAtUtc = DateTime.UtcNow;
                        run.UpdatedBy = "sim";
                        await db.SaveChangesAsync();
                        var batches = await db.Batches.AsNoTracking().Where(x => x.RunId == run.Id).OrderBy(x => x.BatchNumber).ToListAsync();
                        await _live.PublishRunAsync(run, run.Product, batches, "simulator_run_stopped");
                    }
                }
                catch { /* ignore */ }
            }

            StopInternal();
        }
    }


    private static decimal Mid(decimal? min, decimal? max, decimal fallback)
    {
        if (min.HasValue && max.HasValue) return (min.Value + max.Value) / 2m;
        if (min.HasValue) return min.Value;
        if (max.HasValue) return max.Value;
        return fallback;
    }

    private static decimal Target(decimal? target, decimal? min, decimal? max, decimal fallback)
    {
        if (target.HasValue) return target.Value;
        return Mid(min, max, fallback);
    }

    private static decimal Above(decimal? max, decimal current, decimal amount)
    {
        return Math.Round((max ?? current) + amount, 2);
    }

    private static decimal StableValue(Random rnd, decimal center, decimal amplitude)
    {
        var jitter = (decimal)(rnd.NextDouble() * 2d - 1d) * amplitude;
        return Math.Round(center + jitter, 2);
    }

    private static string BuildPieceUid(Guid runId, string point, DateTime tsUtc, int idx)
        => $"{runId:N}:{point}:{tsUtc:O}:{idx}";

    private static decimal EstimateWeight(decimal volumeMm3, decimal densityGPerCm3)
    {
        // volume mm3 -> cm3: divide by 1000
        var volumeCm3 = volumeMm3 / 1000m;
        return Math.Round(volumeCm3 * densityGPerCm3, 1);
    }
}

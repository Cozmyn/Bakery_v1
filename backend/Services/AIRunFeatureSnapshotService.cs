using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Builds one AI-ready historical feature snapshot per completed run.
/// Step 3 intentionally performs only deterministic feature extraction; it does not create
/// deviations, root causes, recommendations, or LLM output.
/// </summary>
public class AIRunFeatureSnapshotService
{
    private const string SourceName = "ai-advisor-step3";
    private readonly AppDbContext _db;
    private readonly OeeService _oee;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AIRunFeatureSnapshotService> _logger;

    public AIRunFeatureSnapshotService(
        AppDbContext db,
        OeeService oee,
        IConfiguration configuration,
        ILogger<AIRunFeatureSnapshotService> logger)
    {
        _db = db;
        _oee = oee;
        _configuration = configuration;
        _logger = logger;
    }

    public record RecalculateRequest(
        Guid? RunId,
        Guid? ProductId,
        DateTime? FromUtc,
        DateTime? ToUtc,
        bool Force = false,
        int MaxRuns = 250);

    public record RunSnapshotResult(
        Guid RunId,
        Guid ProductId,
        string Status,
        bool Created,
        bool Updated,
        decimal DataCompletenessScore,
        int DataQualityIssueCount,
        string? Message);

    public record RecalculateResult(
        int RequestedRuns,
        int ProcessedRuns,
        int CreatedSnapshots,
        int UpdatedSnapshots,
        int SkippedRuns,
        int DataQualityIssues,
        DateTime GeneratedAtUtc,
        List<RunSnapshotResult> Runs);

    private sealed record MeasurementSummary(
        PointCode Point,
        int Count,
        decimal AvgLength,
        decimal AvgWidth,
        decimal AvgHeight,
        decimal AvgWeight,
        decimal? AvgDoughTemperature,
        int OutOfToleranceCount);

    public async Task<RecalculateResult> RecalculateAsync(RecalculateRequest request, CancellationToken ct)
    {
        var maxRuns = Math.Clamp(request.MaxRuns <= 0 ? 250 : request.MaxRuns, 1, 2000);

        var query = _db.Runs.AsNoTracking()
            .Include(x => x.Product)
            .Where(x => x.EndUtc != null || x.Status == RunStatus.Closed);

        if (request.RunId is not null)
            query = query.Where(x => x.Id == request.RunId.Value);

        if (request.ProductId is not null)
            query = query.Where(x => x.ProductId == request.ProductId.Value);

        if (request.FromUtc is not null)
            query = query.Where(x => x.StartUtc >= request.FromUtc.Value);

        if (request.ToUtc is not null)
            query = query.Where(x => x.StartUtc <= request.ToUtc.Value);

        var runs = await query
            .OrderByDescending(x => x.StartUtc)
            .Take(maxRuns)
            .ToListAsync(ct);

        var results = new List<RunSnapshotResult>();
        var created = 0;
        var updated = 0;
        var skipped = 0;
        var issues = 0;

        foreach (var run in runs)
        {
            ct.ThrowIfCancellationRequested();

            var existing = await _db.AIRunFeatureSnapshots
                .FirstOrDefaultAsync(x => x.RunId == run.Id, ct);

            if (existing is not null && !request.Force)
            {
                skipped++;
                results.Add(new RunSnapshotResult(
                    run.Id,
                    run.ProductId,
                    "skipped_existing_snapshot",
                    Created: false,
                    Updated: false,
                    existing.DataCompletenessScore,
                    DataQualityIssueCount: 0,
                    Message: "Snapshot already exists. Set force=true to recalculate."));
                continue;
            }

            try
            {
                var outcome = await CreateOrUpdateSnapshotAsync(run, existing, ct);
                if (outcome.Created) created++;
                if (outcome.Updated) updated++;
                issues += outcome.DataQualityIssueCount;
                results.Add(outcome);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to build AI run feature snapshot for run {RunId}", run.Id);
                skipped++;
                results.Add(new RunSnapshotResult(
                    run.Id,
                    run.ProductId,
                    "error",
                    Created: false,
                    Updated: false,
                    DataCompletenessScore: 0m,
                    DataQualityIssueCount: 1,
                    Message: ex.Message));
            }
        }

        return new RecalculateResult(
            RequestedRuns: runs.Count,
            ProcessedRuns: results.Count(x => x.Status is "created" or "updated"),
            CreatedSnapshots: created,
            UpdatedSnapshots: updated,
            SkippedRuns: skipped,
            DataQualityIssues: issues,
            GeneratedAtUtc: DateTime.UtcNow,
            Runs: results);
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var total = await _db.AIRunFeatureSnapshots.CountAsync(ct);
        var products = await _db.AIRunFeatureSnapshots.AsNoTracking()
            .GroupBy(x => x.ProductId)
            .Select(g => new
            {
                productId = g.Key,
                snapshotCount = g.Count(),
                averageDataCompletenessScore = g.Average(x => x.DataCompletenessScore),
                firstRunStartUtc = g.Min(x => x.RunStartUtc),
                lastRunStartUtc = g.Max(x => x.RunStartUtc)
            })
            .OrderByDescending(x => x.snapshotCount)
            .Take(25)
            .ToListAsync(ct);

        var eligibleClosedRuns = await _db.Runs.AsNoTracking()
            .CountAsync(x => x.EndUtc != null || x.Status == RunStatus.Closed, ct);

        var lowCompleteness = await _db.AIRunFeatureSnapshots.AsNoTracking()
            .CountAsync(x => x.DataCompletenessScore < 0.60m, ct);

        var openQualityIssues = await _db.AIDataQualityIssues.AsNoTracking()
            .CountAsync(x => x.DataSource == "RUN_FEATURE_SNAPSHOT" && x.Status == "OPEN", ct);

        return new
        {
            totalSnapshots = total,
            eligibleClosedRuns,
            missingSnapshots = Math.Max(0, eligibleClosedRuns - total),
            lowCompletenessSnapshots = lowCompleteness,
            openDataQualityIssues = openQualityIssues,
            products,
            generatedAtUtc = DateTime.UtcNow
        };
    }

    private async Task<RunSnapshotResult> CreateOrUpdateSnapshotAsync(Run run, AIRunFeatureSnapshot? existing, CancellationToken ct)
    {
        var endUtc = run.EndUtc ?? run.ProductionEndUtc;
        if (endUtc is null)
        {
            await ReplaceDataQualityIssues(run.Id, run.ProductId, new[]
            {
                QualityIssue(run.Id, run.ProductId, "MISSING_RUN_END", "Run has no end time", "Historical snapshots are generated only for completed/closed runs.", AISeverity.Warning, "Runs")
            }, ct);
            await _db.SaveChangesAsync(ct);

            return new RunSnapshotResult(run.Id, run.ProductId, "skipped_no_end_time", false, false, 0m, 1, "Run has no EndUtc or ProductionEndUtc.");
        }

        var recipe = await _db.ProductRecipes.AsNoTracking()
            .Where(x => x.ProductId == run.ProductId && x.IsCurrent)
            .OrderByDescending(x => x.Version)
            .FirstOrDefaultAsync(ct);

        var processLimits = await _db.ProductProcessLimits.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ProductId == run.ProductId, ct);

        var shiftCode = await ResolveShiftCodeAsync(run.StartUtc, ct);
        var lineId = string.IsNullOrWhiteSpace(run.LineId) ? (_configuration.GetValue<string>("Advisor:DefaultLineId") ?? "LINE-1") : run.LineId;

        var measurements = await GetMeasurementSummaries(run.Id, run.ProductId, ct);
        measurements.TryGetValue(PointCode.P1, out var p1);
        measurements.TryGetValue(PointCode.P2, out var p2);
        measurements.TryGetValue(PointCode.P3, out var p3);

        decimal? producedQuantityP1 = p1?.Count;
        decimal? confirmedQuantityP2 = p2?.Count;
        decimal? p3Quantity = p3?.Count;

        // P1/P2 are upstream production bases and must not be labelled as final sellable output.
        // The legacy ActualQuantity column is kept for compatibility and is populated later from P3 or P3-derived packaging equivalent only.
        decimal? actualQuantity = null;

        var durationMinutes = Math.Max(0m, (decimal)(endUtc.Value - run.StartUtc).TotalMinutes);
        var durationHours = durationMinutes <= 0 ? 0m : durationMinutes / 60m;

        var telemetry = await _db.LineTelemetryEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= run.StartUtc && x.TsUtc <= endUtc.Value)
            .Select(x => new
            {
                x.ProoferTemperatureC,
                x.ProoferTimeMinutes,
                x.LineSpeedMps,
                x.ProductsPerHour,
                x.OvenZone1TemperatureC,
                x.OvenZone2TemperatureC,
                x.OvenZone3TemperatureC,
                x.OvenZone4TemperatureC,
                x.CoolerTemperatureC,
                x.FreezerTemperatureC,
                x.AmbientTemperatureC,
                x.AmbientHumidityPct
            })
            .ToListAsync(ct);

        var encoderSpeeds = await _db.EncoderEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= run.StartUtc && x.TsUtc <= endUtc.Value && !x.IsStopped && x.SpeedMps > 0.05m)
            .Select(x => x.SpeedMps)
            .ToListAsync(ct);

        var vis = await _db.VisualDefectEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= run.StartUtc && x.TsUtc <= endUtc.Value)
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Defects = g.Sum(x => x.IsDefect ? 1 : 0) })
            .FirstOrDefaultAsync(ct);

        decimal? inspectedQuantityVis = vis?.Total;
        decimal? manualSortLossQuantity = inspectedQuantityVis.HasValue && p3Quantity.HasValue
            ? Math.Max(0m, inspectedQuantityVis.Value - p3Quantity.Value)
            : null;
        var productsPerBox = processLimits?.PackProductsPerBoxTarget is decimal ppb && ppb > 0
            ? (int?)Math.Max(1, (int)Math.Floor(ppb))
            : null;
        int? expectedFullBoxCount = productsPerBox.HasValue && p3Quantity.HasValue
            ? (int?)((int)Math.Floor(p3Quantity.Value / productsPerBox.Value))
            : null;
        decimal? packagedProductEquivalent = expectedFullBoxCount.HasValue && productsPerBox.HasValue
            ? expectedFullBoxCount.Value * productsPerBox.Value
            : null;
        decimal? sellableQuantity = p3Quantity ?? packagedProductEquivalent;
        actualQuantity = sellableQuantity;
        var sellableQuantityBasis = p3Quantity.HasValue
            ? "P3Quantity"
            : packagedProductEquivalent.HasValue
                ? "PackagedProductEquivalent"
                : "Unavailable";
        var sellableQuantityBasisSource = p3Quantity.HasValue
            ? "P3 count after VIS/VIES inspection and manual sorting"
            : packagedProductEquivalent.HasValue
                ? "Expected full boxes converted back to product-equivalent from P3-derived packaging logic"
                : "P3 and packaging-equivalent counts are unavailable; upstream P1/P2 counts retained separately only";

        var downtime = await _db.OperatorPrompts.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.Type == "DOWNTIME_REQUIRED" && x.Status == PromptStatus.Resolved && x.ResolvedAtUtc != null)
            .Select(x => new { x.TriggeredAtUtc, x.ResolvedAtUtc, x.ReasonCode })
            .ToListAsync(ct);

        var downtimeMinutes = downtime.Sum(x => Math.Max(0m, (decimal)(x.ResolvedAtUtc!.Value - x.TriggeredAtUtc).TotalMinutes));
        var downtimeEventsCount = downtime.Count;

        var packagingLoad = await _db.PackagingLoadEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= run.StartUtc && x.TsUtc <= endUtc.Value)
            .Select(x => new { x.ProductsInBox, x.TargetProductsInBox })
            .ToListAsync(ct);

        var packagingWeight = await _db.PackagingWeightEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= run.StartUtc && x.TsUtc <= endUtc.Value)
            .Select(x => x.WeightG)
            .ToListAsync(ct);


        var batches = await _db.Batches.AsNoTracking()
            .Where(x => x.RunId == run.Id)
            .Select(x => new { x.ProofingActualMinutes })
            .ToListAsync(ct);

        var oee = await _oee.ComputeRun(run.Id, 60, "strict");
        var oeeAvailability = AverageOrNull(oee.Totals.Segments.Select(x => x.Availability).ToList());
        var oeePerformance = AverageOrNull(oee.Totals.Segments.Select(x => x.Performance).ToList());
        var oeeQuality = AverageOrNull(oee.Totals.Segments.Select(x => x.Quality).ToList());
        decimal? oeeTotal = oee.Ok ? oee.Totals.TotalOee : null;

        var lineSpeed = AverageOrNull(telemetry.Where(x => x.LineSpeedMps.HasValue).Select(x => x.LineSpeedMps!.Value).ToList())
            ?? AverageOrNull(encoderSpeeds);
        var productsPerHour = AverageOrNull(telemetry.Where(x => x.ProductsPerHour.HasValue).Select(x => x.ProductsPerHour!.Value).ToList())
            ?? (durationHours > 0 && actualQuantity.HasValue ? Math.Round(actualQuantity.Value / durationHours, 2) : null);

        var packagingRejectCount = packagingLoad.Count(x => x.TargetProductsInBox > 0 && x.ProductsInBox != x.TargetProductsInBox);
        decimal? packagingRejectRate = packagingLoad.Count == 0 ? null : Math.Round((decimal)packagingRejectCount / packagingLoad.Count * 100m, 4);

        decimal? defectRatePct = vis is null || vis.Total == 0 ? null : Math.Round((decimal)vis.Defects / vis.Total * 100m, 4);
        var rejectRatePct = p3 is null || p3.Count == 0 ? defectRatePct : Math.Round((decimal)p3.OutOfToleranceCount / p3.Count * 100m, 4);

        var dataCompleteness = CalculateDataCompleteness(
            run,
            recipe,
            processLimits,
            p1,
            p2,
            p3,
            telemetry.Count,
            encoderSpeeds.Count,
            vis?.Total ?? 0,
            packagingLoad.Count + packagingWeight.Count);

        var snapshot = existing ?? new AIRunFeatureSnapshot
        {
            Id = Guid.NewGuid(),
            RunId = run.Id,
            ProductId = run.ProductId,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = SourceName,
            Source = SourceName
        };

        snapshot.ProductId = run.ProductId;
        snapshot.RecipeId = recipe?.Id;
        snapshot.RecipeVersion = recipe?.Version.ToString();
        snapshot.LineId = lineId;
        snapshot.ShiftCode = shiftCode;
        snapshot.RunStartUtc = run.StartUtc;
        snapshot.RunEndUtc = endUtc;
        snapshot.RunDurationMinutes = Math.Round(durationMinutes, 2);
        snapshot.PlannedQuantity = null;
        snapshot.ActualQuantity = actualQuantity;
        snapshot.ProducedQuantityP1 = producedQuantityP1;
        snapshot.ConfirmedQuantityP2 = confirmedQuantityP2;
        snapshot.InspectedQuantityVIS = inspectedQuantityVis;
        snapshot.P3Quantity = p3Quantity;
        snapshot.PackagedFullBoxCount = expectedFullBoxCount;
        snapshot.PackagedProductEquivalent = packagedProductEquivalent;
        snapshot.ManualSortLossQuantity = manualSortLossQuantity;
        snapshot.SellableQuantityBasis = sellableQuantityBasis;
        snapshot.QuantityBasisJson = JsonSerializer.Serialize(new
        {
            selectedBasis = sellableQuantityBasis,
            selectedQuantity = sellableQuantity,
            selectedBasisSource = sellableQuantityBasisSource,
            producedQuantityP1,
            confirmedQuantityP2,
            inspectedQuantityVis,
            p3Quantity,
            expectedFullBoxCount,
            productsPerBox,
            packagedProductEquivalent,
            manualSortLossQuantity,
            rule = "P1/P2 are upstream counts; VIS is count/time cohort inspection; P3 is after VIS and manual sorting; packaging is floor(P3Count / ProductsPerBox)."
        });
        snapshot.ActualProductsPerHour = productsPerHour;
        snapshot.OeeAvailability = oeeAvailability;
        snapshot.OeePerformance = oeePerformance;
        snapshot.OeeQuality = oeeQuality;
        snapshot.OeeTotal = oeeTotal;
        snapshot.DefectRatePct = defectRatePct;
        snapshot.RejectRatePct = rejectRatePct;
        snapshot.DowntimeMinutes = Math.Round(downtimeMinutes, 2);
        snapshot.DowntimeEventsCount = downtimeEventsCount;
        snapshot.UnplannedDowntimeMinutes = Math.Round(downtimeMinutes, 2);
        snapshot.AverageLineSpeed = lineSpeed;
        snapshot.AverageEncoderSpeed = AverageOrNull(encoderSpeeds);
        snapshot.SpeedStabilityScore = CoefficientOfVariationOrNull(encoderSpeeds);
        snapshot.AverageP1Length = p1?.AvgLength;
        snapshot.AverageP1Width = p1?.AvgWidth;
        snapshot.AverageP1Height = p1?.AvgHeight;
        snapshot.AverageP2Length = p2?.AvgLength;
        snapshot.AverageP2Width = p2?.AvgWidth;
        snapshot.AverageP2Height = p2?.AvgHeight;
        snapshot.AverageP3Length = p3?.AvgLength;
        snapshot.AverageP3Width = p3?.AvgWidth;
        snapshot.AverageP3Height = p3?.AvgHeight;
        snapshot.AverageEstimatedWeightG = p3?.AvgWeight ?? p2?.AvgWeight ?? p1?.AvgWeight;
        snapshot.AverageBoxWeightG = AverageOrNull(packagingWeight);
        snapshot.PackagingRejectCount = packagingRejectCount;
        snapshot.PackagingRejectRate = packagingRejectRate;
        snapshot.AverageProoferTemperature = AverageOrNull(telemetry.Where(x => x.ProoferTemperatureC.HasValue).Select(x => x.ProoferTemperatureC!.Value).ToList());
        snapshot.AverageProoferTime = AverageOrNull(telemetry.Where(x => x.ProoferTimeMinutes.HasValue).Select(x => x.ProoferTimeMinutes!.Value).ToList())
            ?? AverageOrNull(batches.Where(x => x.ProofingActualMinutes.HasValue).Select(x => (decimal)x.ProofingActualMinutes!.Value).ToList());
        snapshot.AverageOvenZone1Temperature = AverageOrNull(telemetry.Where(x => x.OvenZone1TemperatureC.HasValue).Select(x => x.OvenZone1TemperatureC!.Value).ToList());
        snapshot.AverageOvenZone2Temperature = AverageOrNull(telemetry.Where(x => x.OvenZone2TemperatureC.HasValue).Select(x => x.OvenZone2TemperatureC!.Value).ToList());
        snapshot.AverageOvenZone3Temperature = AverageOrNull(telemetry.Where(x => x.OvenZone3TemperatureC.HasValue).Select(x => x.OvenZone3TemperatureC!.Value).ToList());
        snapshot.AverageOvenZone4Temperature = AverageOrNull(telemetry.Where(x => x.OvenZone4TemperatureC.HasValue).Select(x => x.OvenZone4TemperatureC!.Value).ToList());
        snapshot.AverageCoolerTemperature = AverageOrNull(telemetry.Where(x => x.CoolerTemperatureC.HasValue).Select(x => x.CoolerTemperatureC!.Value).ToList());
        snapshot.AverageFreezerTemperature = AverageOrNull(telemetry.Where(x => x.FreezerTemperatureC.HasValue).Select(x => x.FreezerTemperatureC!.Value).ToList());
        snapshot.AverageAmbientTemperature = AverageOrNull(telemetry.Where(x => x.AmbientTemperatureC.HasValue).Select(x => x.AmbientTemperatureC!.Value).ToList());
        snapshot.AverageAmbientHumidity = AverageOrNull(telemetry.Where(x => x.AmbientHumidityPct.HasValue).Select(x => x.AmbientHumidityPct!.Value).ToList());
        snapshot.AverageDoughTemperature = AverageOrNull(new[] { p1?.AvgDoughTemperature, p2?.AvgDoughTemperature }.Where(x => x.HasValue).Select(x => x!.Value).ToList());
        snapshot.AverageWaterTemperature = null;
        snapshot.DataCompletenessScore = dataCompleteness;
        snapshot.UpdatedAtUtc = DateTime.UtcNow;
        snapshot.UpdatedBy = SourceName;
        snapshot.DataStamp = Guid.NewGuid().ToString("N");

        if (existing is null)
            _db.AIRunFeatureSnapshots.Add(snapshot);

        var qualityIssues = BuildDataQualityIssues(run, recipe, processLimits, p1, p2, p3, telemetry.Count, encoderSpeeds.Count, vis?.Total ?? 0, packagingLoad.Count + packagingWeight.Count, dataCompleteness);
        await ReplaceDataQualityIssues(run.Id, run.ProductId, qualityIssues, ct);

        await _db.SaveChangesAsync(ct);

        return new RunSnapshotResult(
            run.Id,
            run.ProductId,
            existing is null ? "created" : "updated",
            Created: existing is null,
            Updated: existing is not null,
            dataCompleteness,
            qualityIssues.Count,
            Message: null);
    }

    private async Task<Dictionary<PointCode, MeasurementSummary>> GetMeasurementSummaries(Guid runId, Guid productId, CancellationToken ct)
    {
        var tolerances = await _db.ProductTolerances.AsNoTracking()
            .Where(x => x.ProductId == productId)
            .ToDictionaryAsync(x => x.Point, ct);

        var measurements = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId)
            .Select(x => new
            {
                x.Point,
                x.LengthMm,
                x.WidthMm,
                x.HeightMm,
                x.VolumeMm3,
                x.EstimatedWeightG,
                x.DoughTemperatureC
            })
            .ToListAsync(ct);

        var result = new Dictionary<PointCode, MeasurementSummary>();
        foreach (var group in measurements.GroupBy(x => x.Point))
        {
            tolerances.TryGetValue(group.Key, out var tol);
            var values = group.ToList();
            var oot = values.Count(x => !IsWithinTolerance(x.WidthMm, x.LengthMm, x.HeightMm, x.VolumeMm3, x.EstimatedWeightG, tol));
            result[group.Key] = new MeasurementSummary(
                group.Key,
                values.Count,
                Math.Round(values.Average(x => x.LengthMm), 3),
                Math.Round(values.Average(x => x.WidthMm), 3),
                Math.Round(values.Average(x => x.HeightMm), 3),
                Math.Round(values.Average(x => x.EstimatedWeightG), 3),
                AverageOrNull(values.Where(x => x.DoughTemperatureC.HasValue).Select(x => x.DoughTemperatureC!.Value).ToList()),
                oot);
        }

        return result;
    }

    private static bool IsWithinTolerance(decimal width, decimal length, decimal height, decimal volume, decimal weight, ProductTolerance? tol)
    {
        if (tol is null) return true;
        return width >= (tol.WidthMinMm ?? decimal.MinValue) && width <= (tol.WidthMaxMm ?? decimal.MaxValue)
            && length >= (tol.LengthMinMm ?? decimal.MinValue) && length <= (tol.LengthMaxMm ?? decimal.MaxValue)
            && height >= (tol.HeightMinMm ?? decimal.MinValue) && height <= (tol.HeightMaxMm ?? decimal.MaxValue)
            && volume >= (tol.VolumeMinMm3 ?? decimal.MinValue) && volume <= (tol.VolumeMaxMm3 ?? decimal.MaxValue)
            && weight >= (tol.WeightMinG ?? decimal.MinValue) && weight <= (tol.WeightMaxG ?? decimal.MaxValue);
    }

    private async Task<string?> ResolveShiftCodeAsync(DateTime runStartUtc, CancellationToken ct)
    {
        var shifts = await _db.ShiftCalendars.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(ct);

        if (shifts.Count == 0) return null;

        // Current project stores shift times as plant local times, but this service does not receive
        // a timezone from the UI. Until a plant timezone setting is added, use UTC clock consistently.
        var minuteOfDay = runStartUtc.Hour * 60 + runStartUtc.Minute;
        foreach (var shift in shifts)
        {
            var start = shift.StartHour * 60 + shift.StartMinute;
            var end = (start + shift.DurationMinutes) % 1440;
            var matches = start < end
                ? minuteOfDay >= start && minuteOfDay < end
                : minuteOfDay >= start || minuteOfDay < end;
            if (matches) return shift.ShiftCode;
        }

        return shifts.FirstOrDefault()?.ShiftCode;
    }

    private async Task ReplaceDataQualityIssues(Guid runId, Guid productId, IReadOnlyList<AIDataQualityIssue> issues, CancellationToken ct)
    {
        var existing = await _db.AIDataQualityIssues
            .Where(x => x.RunId == runId && x.DataSource == "RUN_FEATURE_SNAPSHOT" && x.Source == SourceName && x.Status == "OPEN")
            .ToListAsync(ct);

        if (existing.Count > 0)
            _db.AIDataQualityIssues.RemoveRange(existing);

        foreach (var issue in issues)
        {
            issue.RunId = runId;
            issue.ProductId = productId;
            issue.CreatedAtUtc = DateTime.UtcNow;
            issue.CreatedBy = SourceName;
            issue.Source = SourceName;
            issue.DataStamp = Guid.NewGuid().ToString("N");
            _db.AIDataQualityIssues.Add(issue);
        }
    }

    private static List<AIDataQualityIssue> BuildDataQualityIssues(
        Run run,
        ProductRecipe? recipe,
        ProductProcessLimits? processLimits,
        MeasurementSummary? p1,
        MeasurementSummary? p2,
        MeasurementSummary? p3,
        int telemetryCount,
        int encoderCount,
        int visCount,
        int packagingCount,
        decimal dataCompleteness)
    {
        var issues = new List<AIDataQualityIssue>();
        void Add(string code, string title, string detail, AISeverity severity, string source, string? metric = null)
            => issues.Add(QualityIssue(run.Id, run.ProductId, code, title, detail, severity, source, metric));

        if (recipe is null)
            Add("NO_RECIPE_CONTEXT", "No current recipe context", "Snapshot can still be created, but benchmarks will not be recipe-version-specific.", AISeverity.Watch, "ProductRecipes");
        if (processLimits is null)
            Add("NO_PROCESS_LIMITS", "No process limits configured", "Future AI steps will need process limits for safe target comparison.", AISeverity.Warning, "ProductProcessLimits");
        if (p1 is null || p1.Count == 0)
            Add("NO_P1_MEASUREMENTS", "No P1 measurements", "P1 baseline and P1-to-P2 growth analysis will be unavailable for this run.", AISeverity.Watch, "MeasurementEvents", "P1");
        if (p2 is null || p2.Count == 0)
            Add("NO_P2_MEASUREMENTS", "No P2 measurements", "Proofing growth analysis will be unavailable for this run.", AISeverity.Watch, "MeasurementEvents", "P2");
        if (p3 is null || p3.Count == 0)
            Add("NO_P3_MEASUREMENTS", "No P3 measurements", "Final product quantity, final dimensions, and estimated final weight are unreliable for this run.", AISeverity.Warning, "MeasurementEvents", "P3");
        if (telemetryCount == 0)
            Add("NO_LINE_TELEMETRY", "No line telemetry", "Process variables such as proofer, oven, cooler, freezer, ambient temperature, ambient humidity, and live products/hour are unavailable.", AISeverity.Warning, "LineTelemetryEvents");
        if ((p1?.AvgDoughTemperature is null) && (p2?.AvgDoughTemperature is null))
            Add("NO_P1_P2_DOUGH_TEMPERATURE", "No P1/P2 dough temperature", "P1/P2 measurements did not include dough temperature, so dough-temperature evidence is unavailable for this run.", AISeverity.Info, "MeasurementEvents", "DOUGH_TEMPERATURE");
        if (encoderCount == 0)
            Add("NO_ENCODER_EVENTS", "No encoder speed events", "Speed stability and encoder-speed baselines are unavailable.", AISeverity.Watch, "EncoderEvents");
        if (visCount == 0)
            Add("NO_VIS_EVENTS", "No vision defect events", "Defect-rate and defect Pareto analysis will be unavailable for this run.", AISeverity.Watch, "VisualDefectEvents");
        if (packagingCount == 0)
            Add("NO_PACKAGING_EVENTS", "No packaging events", "Box weight, box count, and packaging reject analysis will be unavailable for this run.", AISeverity.Watch, "PackagingEvents");
        if (dataCompleteness < 0.60m)
            Add("LOW_COMPLETENESS_SCORE", "Low AI data completeness", $"Completeness score is {dataCompleteness:0.00}. Future AI recommendations from this run should be low confidence.", AISeverity.Warning, "AI_RunFeatureSnapshots");

        return issues;
    }

    private static AIDataQualityIssue QualityIssue(Guid runId, Guid productId, string code, string title, string detail, AISeverity severity, string source, string? metric = null)
    {
        return new AIDataQualityIssue
        {
            RunId = runId,
            ProductId = productId,
            IssueCode = code,
            IssueTitle = title,
            IssueDetail = detail,
            Severity = severity,
            Status = "OPEN",
            DataSource = "RUN_FEATURE_SNAPSHOT",
            MetricCode = metric,
            ObservedAtUtc = DateTime.UtcNow,
            EvidenceJson = "{}"
        };
    }

    private static decimal CalculateDataCompleteness(
        Run run,
        ProductRecipe? recipe,
        ProductProcessLimits? processLimits,
        MeasurementSummary? p1,
        MeasurementSummary? p2,
        MeasurementSummary? p3,
        int telemetryCount,
        int encoderCount,
        int visCount,
        int packagingCount)
    {
        var checks = new[]
        {
            run.ProductId != Guid.Empty,
            run.EndUtc is not null || run.ProductionEndUtc is not null,
            recipe is not null,
            processLimits is not null,
            p1 is not null && p1.Count > 0,
            p2 is not null && p2.Count > 0,
            p3 is not null && p3.Count > 0,
            telemetryCount > 0,
            encoderCount > 0,
            visCount > 0,
            packagingCount > 0,
            (p1?.AvgDoughTemperature is not null) || (p2?.AvgDoughTemperature is not null)
        };

        return Math.Round((decimal)checks.Count(x => x) / checks.Length, 4);
    }

    private static decimal? AverageOrNull(IReadOnlyList<decimal> values)
    {
        if (values.Count == 0) return null;
        return Math.Round(values.Average(), 4);
    }

    private static decimal? CoefficientOfVariationOrNull(IReadOnlyList<decimal> values)
    {
        if (values.Count < 2) return null;
        var avg = values.Average();
        if (avg == 0) return null;
        var variance = values.Select(v => Math.Pow((double)(v - avg), 2)).Average();
        var std = (decimal)Math.Sqrt(variance);
        return Math.Round(std / avg, 4);
    }
}

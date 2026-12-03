using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Step 5 service that converts current live production data into AI-ready feature windows.
/// It is deterministic and does not create root causes, recommendations, or LLM output.
/// </summary>
public class AILiveFeatureWindowService
{
    private const string SourceName = "ai-advisor-step5-live-window";
    private readonly AppDbContext _db;
    private readonly OeeService _oee;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AILiveFeatureWindowService> _logger;

    public AILiveFeatureWindowService(
        AppDbContext db,
        OeeService oee,
        IConfiguration configuration,
        ILogger<AILiveFeatureWindowService> logger)
    {
        _db = db;
        _oee = oee;
        _configuration = configuration;
        _logger = logger;
    }

    public record CreateWindowRequest(Guid? RunId, DateTime? WindowStartUtc, DateTime? WindowEndUtc, bool Force = false);

    public record CreateWindowResult(
        bool Created,
        bool Updated,
        bool Skipped,
        string Status,
        Guid? RunId,
        Guid? LiveWindowFeatureId,
        DateTime? WindowStartUtc,
        DateTime? WindowEndUtc,
        decimal DataCompletenessScore,
        int DataQualityIssueCount,
        string? Message,
        LiveWindowSourceTrace? SourceTrace);

    public record LiveWindowValidationPolicy(
        int ConfiguredWindowMinutes,
        decimal MinimumCompletenessScore,
        string TimestampBasis,
        string WindowInclusionRule,
        string TimezoneRule,
        string MissingMetricRule,
        string SourceTraceRule);

    public record LiveWindowSourceTrace(
        decimal ConfiguredWindowMinutes,
        decimal ActualWindowMinutes,
        bool WindowClampedToRunStart,
        bool UsesUtcTimestampsOnly,
        int MeasurementEvents,
        int MeasurementP1Count,
        int MeasurementP2Count,
        int MeasurementP3Count,
        int VisualDefectEvents,
        int VisualDefectsFlagged,
        int OperatorPrompts,
        int DowntimePrompts,
        int LineTelemetryEvents,
        int AmbientTemperatureEvents,
        int AmbientHumidityEvents,
        int DoughTemperatureEvents,
        int EncoderEvents,
        int PackagingWeightEvents,
        int PackagingLoadEvents);

    private sealed record MeasurementPointSummary(PointCode Point, int Count, decimal AvgLength, decimal AvgWidth, decimal AvgHeight, decimal AvgWeight, int OutOfToleranceCount);

    private sealed record MissingMetricRule(string MetricCode, string Title, string Detail, AISeverity Severity, Func<AILiveWindowFeature, bool> IsMissing);

    public async Task<CreateWindowResult> CreateLatestWindowAsync(CreateWindowRequest request, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var windowMinutes = Math.Clamp(_configuration.GetValue<int?>("Advisor:LiveWindowMinutes") ?? 5, 1, 60);
        var windowEnd = NormalizeUtc(request.WindowEndUtc ?? now);
        var windowStart = NormalizeUtc(request.WindowStartUtc ?? windowEnd.AddMinutes(-windowMinutes));
        var requestedWindowStart = windowStart;

        var run = await ResolveRunAsync(request.RunId, windowEnd, ct);
        if (run is null)
        {
            return new CreateWindowResult(false, false, true, "skipped_no_active_run", null, null, windowStart, windowEnd, 0m, 0,
                "No active run was found. Live windows are created only when a run is Running, Stopped, or Draining.", null);
        }

        var runStartUtc = NormalizeUtc(run.StartUtc);
        if (windowStart < runStartUtc)
            windowStart = runStartUtc;
        if (windowEnd <= windowStart)
            windowEnd = windowStart.AddMinutes(1);

        var clampedToRunStart = windowStart != requestedWindowStart;

        var existing = await _db.AILiveWindowFeatures
            .FirstOrDefaultAsync(x => x.RunId == run.Id && x.WindowStartUtc == windowStart && x.WindowEndUtc == windowEnd, ct);

        if (existing is not null && !request.Force)
        {
            var existingSourceTrace = await BuildSourceTraceAsync(run.Id, windowStart, windowEnd, clampedToRunStart, ct);
            var existingIssueCount = await _db.AIDataQualityIssues.AsNoTracking()
                .CountAsync(x => x.LiveWindowFeatureId == existing.Id && x.DataSource == "LIVE_FEATURE_WINDOW" && x.Status == "OPEN", ct);
            return new CreateWindowResult(false, false, true, "skipped_existing_window", run.Id, existing.Id, windowStart, windowEnd,
                existing.DataCompletenessScore, existingIssueCount, "Live feature window already exists. Set force=true to overwrite.", existingSourceTrace);
        }

        try
        {
            var feature = existing ?? new AILiveWindowFeature
            {
                Id = Guid.NewGuid(),
                RunId = run.Id,
                ProductId = run.ProductId,
                CreatedAtUtc = now,
                Source = SourceName
            };

            var sourceTrace = await PopulateFeatureAsync(feature, run, windowStart, windowEnd, clampedToRunStart, ct);

            if (existing is null)
                _db.AILiveWindowFeatures.Add(feature);

            var issues = BuildDataQualityIssues(feature, sourceTrace);
            await ReplaceDataQualityIssues(run.Id, run.ProductId, feature.Id, issues, ct);
            await _db.SaveChangesAsync(ct);

            return new CreateWindowResult(
                Created: existing is null,
                Updated: existing is not null,
                Skipped: false,
                Status: existing is null ? "created" : "updated",
                RunId: run.Id,
                LiveWindowFeatureId: feature.Id,
                WindowStartUtc: windowStart,
                WindowEndUtc: windowEnd,
                DataCompletenessScore: feature.DataCompletenessScore,
                DataQualityIssueCount: issues.Count,
                Message: null,
                SourceTrace: sourceTrace);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to create AI live window for run {RunId}", run.Id);
            return new CreateWindowResult(false, false, true, "error", run.Id, null, windowStart, windowEnd, 0m, 1, ex.Message, null);
        }
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        var total = await _db.AILiveWindowFeatures.AsNoTracking().CountAsync(ct);
        var lastFeature = await _db.AILiveWindowFeatures.AsNoTracking()
            .OrderByDescending(x => x.WindowEndUtc)
            .FirstOrDefaultAsync(ct);

        var last = lastFeature is null ? null : new
        {
            lastFeature.Id,
            lastFeature.RunId,
            lastFeature.ProductId,
            lastFeature.WindowStartUtc,
            lastFeature.WindowEndUtc,
            lastFeature.LineStatus,
            lastFeature.ProductsPerHour,
            lastFeature.OeeTotal,
            lastFeature.DefectRatePct,
            lastFeature.DowntimeMinutes,
            lastFeature.AverageLineSpeed,
            lastFeature.AverageP1Length,
            lastFeature.AverageP1Width,
            lastFeature.AverageP1Height,
            lastFeature.AverageP2Length,
            lastFeature.AverageP2Width,
            lastFeature.AverageP2Height,
            lastFeature.AverageP3Length,
            lastFeature.AverageP3Width,
            lastFeature.AverageP3Height,
            lastFeature.DataCompletenessScore,
            ActualWindowMinutes = Math.Round((decimal)(lastFeature.WindowEndUtc - lastFeature.WindowStartUtc).TotalMinutes, 2),
            UsesUtcTimestampsOnly = lastFeature.WindowStartUtc.Kind != DateTimeKind.Local && lastFeature.WindowEndUtc.Kind != DateTimeKind.Local
        };

        var latestWindowSourceTrace = lastFeature is null
            ? null
            : await BuildSourceTraceAsync(lastFeature.RunId, lastFeature.WindowStartUtc, lastFeature.WindowEndUtc, false, ct);

        var activeRun = await _db.Runs.AsNoTracking()
            .Where(x => x.Status == RunStatus.Running || x.Status == RunStatus.Stopped || x.Status == RunStatus.Draining)
            .OrderByDescending(x => x.StartUtc)
            .Select(x => new
            {
                x.Id,
                x.ProductId,
                ProductCode = x.Product == null ? null : x.Product.Code,
                ProductName = x.Product == null ? null : x.Product.Name,
                ProductLabel = x.Product == null ? x.ProductId.ToString() : x.Product.Code + " - " + x.Product.Name,
                x.LineId,
                x.Status,
                x.StartUtc
            })
            .FirstOrDefaultAsync(ct);

        var openWindowQualityIssues = await _db.AIDataQualityIssues.AsNoTracking()
            .CountAsync(x => x.DataSource == "LIVE_FEATURE_WINDOW" && x.Status == "OPEN", ct);

        return new
        {
            totalLiveWindows = total,
            activeRun,
            latestWindow = last,
            latestWindowSourceTrace,
            openLiveWindowDataQualityIssues = openWindowQualityIssues,
            windowMinutes = Math.Clamp(_configuration.GetValue<int?>("Advisor:LiveWindowMinutes") ?? 5, 1, 60),
            validationPolicy = GetValidationPolicy(),
            generatedAtUtc = DateTime.UtcNow
        };
    }

    private async Task<Run?> ResolveRunAsync(Guid? runId, DateTime windowEndUtc, CancellationToken ct)
    {
        if (runId is not null)
        {
            return await _db.Runs
                .Include(x => x.Product)
                .FirstOrDefaultAsync(x => x.Id == runId.Value, ct);
        }

        return await _db.Runs
            .Include(x => x.Product)
            .Where(x => (x.Status == RunStatus.Running || x.Status == RunStatus.Stopped || x.Status == RunStatus.Draining)
                && x.StartUtc <= windowEndUtc)
            .OrderByDescending(x => x.StartUtc)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<LiveWindowSourceTrace> PopulateFeatureAsync(AILiveWindowFeature feature, Run run, DateTime windowStart, DateTime windowEnd, bool clampedToRunStart, CancellationToken ct)
    {
        var recipe = await _db.ProductRecipes.AsNoTracking()
            .Where(x => x.ProductId == run.ProductId && x.IsCurrent)
            .OrderByDescending(x => x.Version)
            .FirstOrDefaultAsync(ct);

        feature.RunId = run.Id;
        feature.ProductId = run.ProductId;
        feature.RecipeId = recipe?.Id;
        feature.RecipeVersion = recipe?.Version.ToString();
        feature.LineId = string.IsNullOrWhiteSpace(run.LineId) ? (_configuration.GetValue<string>("Advisor:DefaultLineId") ?? "LINE-1") : run.LineId;
        feature.ShiftCode = await ResolveShiftCodeAsync(windowEnd, ct);
        feature.WindowStartUtc = windowStart;
        feature.WindowEndUtc = windowEnd;
        feature.LineStatus = run.Status.ToString();
        feature.UpdatedAtUtc = DateTime.UtcNow;
        feature.Source = SourceName;

        var durationHours = Math.Max((decimal)(windowEnd - windowStart).TotalHours, 1m / 60m);

        var oee = await _oee.ComputeWindow(run.Id, windowStart, windowEnd, windowEnd);
        feature.OeeTotal = oee.TotalOee;
        feature.OeeAvailability = SafeAverage(oee.Segments.Select(x => (decimal?)x.Availability));
        feature.OeePerformance = SafeAverage(oee.Segments.Select(x => (decimal?)x.Performance));
        feature.OeeQuality = SafeAverage(oee.Segments.Select(x => (decimal?)x.Quality));

        var p3Count = await _db.MeasurementEvents.AsNoTracking()
            .CountAsync(x => x.RunId == run.Id && x.Point == PointCode.P3 && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);
        feature.ProductsPerHour = p3Count > 0 ? Math.Round(p3Count / durationHours, 2) : await LatestTelemetryProductsPerHour(run.Id, windowStart, windowEnd, ct);

        var measurements = await GetMeasurementSummaries(run.Id, run.ProductId, windowStart, windowEnd, ct);
        var measurementEvents = measurements.Sum(x => x.Count);
        var p1Count = measurements.FirstOrDefault(x => x.Point == PointCode.P1)?.Count ?? 0;
        var p2Count = measurements.FirstOrDefault(x => x.Point == PointCode.P2)?.Count ?? 0;
        ApplyMeasurementSummaries(feature, measurements);

        var visualTotalReference = await _db.MeasurementEvents.AsNoTracking()
            .CountAsync(x => x.RunId == run.Id && x.Point == PointCode.P2 && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);
        if (visualTotalReference <= 0) visualTotalReference = p3Count;

        var visualDefectEvents = await _db.VisualDefectEvents.AsNoTracking()
            .CountAsync(x => x.RunId == run.Id && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);
        var defectCount = await _db.VisualDefectEvents.AsNoTracking()
            .CountAsync(x => x.RunId == run.Id && x.IsDefect && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);
        feature.DefectRatePct = visualTotalReference > 0 ? Math.Round(defectCount * 100m / visualTotalReference, 2) : null;

        var p3 = measurements.FirstOrDefault(x => x.Point == PointCode.P3);
        feature.RejectRatePct = p3 is not null && p3.Count > 0 ? Math.Round(p3.OutOfToleranceCount * 100m / p3.Count, 2) : null;

        var prompts = await _db.OperatorPrompts.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TriggeredAtUtc >= windowStart && x.TriggeredAtUtc <= windowEnd)
            .ToListAsync(ct);
        var downtimePrompts = prompts.Where(x => x.Type.Contains("DOWNTIME", StringComparison.OrdinalIgnoreCase)).ToList();
        feature.DowntimeEventsCount = downtimePrompts.Count;
        feature.DowntimeMinutes = downtimePrompts
            .Where(x => x.ResolvedAtUtc.HasValue)
            .Select(x => (decimal)Math.Max(0, (x.ResolvedAtUtc!.Value - x.TriggeredAtUtc).TotalMinutes))
            .DefaultIfEmpty(0m)
            .Sum();

        var lineTelemetry = await _db.LineTelemetryEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= windowStart && x.TsUtc <= windowEnd)
            .ToListAsync(ct);
        feature.AverageLineSpeed = SafeAverage(lineTelemetry.Select(x => x.LineSpeedMps));
        feature.AverageProoferTemperature = SafeAverage(lineTelemetry.Select(x => x.ProoferTemperatureC));
        feature.AverageProoferTime = SafeAverage(lineTelemetry.Select(x => x.ProoferTimeMinutes));
        feature.AverageOvenZone1Temperature = SafeAverage(lineTelemetry.Select(x => x.OvenZone1TemperatureC));
        feature.AverageOvenZone2Temperature = SafeAverage(lineTelemetry.Select(x => x.OvenZone2TemperatureC));
        feature.AverageOvenZone3Temperature = SafeAverage(lineTelemetry.Select(x => x.OvenZone3TemperatureC));
        feature.AverageOvenZone4Temperature = SafeAverage(lineTelemetry.Select(x => x.OvenZone4TemperatureC));
        feature.AverageCoolerTemperature = SafeAverage(lineTelemetry.Select(x => x.CoolerTemperatureC));
        feature.AverageFreezerTemperature = SafeAverage(lineTelemetry.Select(x => x.FreezerTemperatureC));
        feature.AverageAmbientTemperature = SafeAverage(lineTelemetry.Select(x => x.AmbientTemperatureC));
        feature.AverageAmbientHumidity = SafeAverage(lineTelemetry.Select(x => x.AmbientHumidityPct));

        var doughTemperatures = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id
                && (x.Point == PointCode.P1 || x.Point == PointCode.P2)
                && x.TsUtc >= windowStart
                && x.TsUtc <= windowEnd
                && x.DoughTemperatureC != null)
            .Select(x => x.DoughTemperatureC!.Value)
            .ToListAsync(ct);
        feature.AverageDoughTemperature = SafeAverage(doughTemperatures);
        feature.AverageWaterTemperature = null;

        var encoderSpeeds = await _db.EncoderEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= windowStart && x.TsUtc <= windowEnd && x.SpeedMps > 0 && !x.IsStopped)
            .Select(x => x.SpeedMps)
            .ToListAsync(ct);
        feature.AverageEncoderSpeed = encoderSpeeds.Count > 0 ? Math.Round(encoderSpeeds.Average(), 4) : null;
        feature.SpeedStabilityScore = CalculateCoefficientOfVariation(encoderSpeeds);

        var boxWeights = await _db.PackagingWeightEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= windowStart && x.TsUtc <= windowEnd)
            .Select(x => x.WeightG)
            .ToListAsync(ct);
        feature.AverageBoxWeightG = boxWeights.Count > 0 ? Math.Round(boxWeights.Average(), 2) : null;

        var packagingLoads = await _db.PackagingLoadEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id && x.TsUtc >= windowStart && x.TsUtc <= windowEnd)
            .ToListAsync(ct);
        if (packagingLoads.Count > 0)
        {
            var rejected = packagingLoads.Count(x => x.TargetProductsInBox > 0 && x.ProductsInBox != x.TargetProductsInBox);
            feature.PackagingRejectRate = Math.Round(rejected * 100m / packagingLoads.Count, 2);
        }
        else
        {
            feature.PackagingRejectRate = null;
        }

        feature.DataCompletenessScore = CalculateCompleteness(feature);

        return new LiveWindowSourceTrace(
            ConfiguredWindowMinutes: Math.Clamp(_configuration.GetValue<int?>("Advisor:LiveWindowMinutes") ?? 5, 1, 60),
            ActualWindowMinutes: Math.Round((decimal)(windowEnd - windowStart).TotalMinutes, 2),
            WindowClampedToRunStart: clampedToRunStart,
            UsesUtcTimestampsOnly: windowStart.Kind != DateTimeKind.Local && windowEnd.Kind != DateTimeKind.Local,
            MeasurementEvents: measurementEvents,
            MeasurementP1Count: p1Count,
            MeasurementP2Count: p2Count,
            MeasurementP3Count: p3Count,
            VisualDefectEvents: visualDefectEvents,
            VisualDefectsFlagged: defectCount,
            OperatorPrompts: prompts.Count,
            DowntimePrompts: downtimePrompts.Count,
            LineTelemetryEvents: lineTelemetry.Count,
            AmbientTemperatureEvents: lineTelemetry.Count(x => x.AmbientTemperatureC.HasValue),
            AmbientHumidityEvents: lineTelemetry.Count(x => x.AmbientHumidityPct.HasValue),
            DoughTemperatureEvents: doughTemperatures.Count,
            EncoderEvents: encoderSpeeds.Count,
            PackagingWeightEvents: boxWeights.Count,
            PackagingLoadEvents: packagingLoads.Count);
    }

    private async Task<LiveWindowSourceTrace> BuildSourceTraceAsync(Guid runId, DateTime windowStart, DateTime windowEnd, bool clampedToRunStart, CancellationToken ct)
    {
        var measurementCounts = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd)
            .GroupBy(x => x.Point)
            .Select(g => new { Point = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int CountFor(PointCode point) => measurementCounts.FirstOrDefault(x => x.Point == point)?.Count ?? 0;

        var visualDefectEvents = await _db.VisualDefectEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);
        var visualDefectsFlagged = await _db.VisualDefectEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId && x.IsDefect && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);
        var prompts = await _db.OperatorPrompts.AsNoTracking()
            .Where(x => x.RunId == runId && x.TriggeredAtUtc >= windowStart && x.TriggeredAtUtc <= windowEnd)
            .Select(x => x.Type)
            .ToListAsync(ct);
        var lineTelemetryEvents = await _db.LineTelemetryEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);
        var ambientTemperatureEvents = await _db.LineTelemetryEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd && x.AmbientTemperatureC != null, ct);
        var ambientHumidityEvents = await _db.LineTelemetryEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd && x.AmbientHumidityPct != null, ct);
        var doughTemperatureEvents = await _db.MeasurementEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId
                && (x.Point == PointCode.P1 || x.Point == PointCode.P2)
                && x.TsUtc >= windowStart
                && x.TsUtc <= windowEnd
                && x.DoughTemperatureC != null, ct);
        var encoderEvents = await _db.EncoderEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd && x.SpeedMps > 0 && !x.IsStopped, ct);
        var packagingWeightEvents = await _db.PackagingWeightEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);
        var packagingLoadEvents = await _db.PackagingLoadEvents.AsNoTracking()
            .CountAsync(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd, ct);

        return new LiveWindowSourceTrace(
            ConfiguredWindowMinutes: Math.Clamp(_configuration.GetValue<int?>("Advisor:LiveWindowMinutes") ?? 5, 1, 60),
            ActualWindowMinutes: Math.Round((decimal)(windowEnd - windowStart).TotalMinutes, 2),
            WindowClampedToRunStart: clampedToRunStart,
            UsesUtcTimestampsOnly: windowStart.Kind != DateTimeKind.Local && windowEnd.Kind != DateTimeKind.Local,
            MeasurementEvents: measurementCounts.Sum(x => x.Count),
            MeasurementP1Count: CountFor(PointCode.P1),
            MeasurementP2Count: CountFor(PointCode.P2),
            MeasurementP3Count: CountFor(PointCode.P3),
            VisualDefectEvents: visualDefectEvents,
            VisualDefectsFlagged: visualDefectsFlagged,
            OperatorPrompts: prompts.Count,
            DowntimePrompts: prompts.Count(x => x.Contains("DOWNTIME", StringComparison.OrdinalIgnoreCase)),
            LineTelemetryEvents: lineTelemetryEvents,
            AmbientTemperatureEvents: ambientTemperatureEvents,
            AmbientHumidityEvents: ambientHumidityEvents,
            DoughTemperatureEvents: doughTemperatureEvents,
            EncoderEvents: encoderEvents,
            PackagingWeightEvents: packagingWeightEvents,
            PackagingLoadEvents: packagingLoadEvents);
    }

    private async Task<decimal?> LatestTelemetryProductsPerHour(Guid runId, DateTime windowStart, DateTime windowEnd, CancellationToken ct)
    {
        var values = await _db.LineTelemetryEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd && x.ProductsPerHour != null)
            .Select(x => x.ProductsPerHour)
            .ToListAsync(ct);
        return SafeAverage(values);
    }

    private async Task<List<MeasurementPointSummary>> GetMeasurementSummaries(Guid runId, Guid productId, DateTime windowStart, DateTime windowEnd, CancellationToken ct)
    {
        var toleranceRows = await _db.ProductTolerances.AsNoTracking()
            .Where(x => x.ProductId == productId)
            .ToListAsync(ct);
        var tolerances = toleranceRows
            .GroupBy(x => x.Point)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAtUtc ?? x.CreatedAtUtc).First());

        var raw = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= windowStart && x.TsUtc <= windowEnd)
            .Select(x => new
            {
                x.Point,
                x.LengthMm,
                x.EstimatedWeightG,
                x.WidthMm,
                x.HeightMm,
                x.VolumeMm3
            })
            .ToListAsync(ct);

        return raw.GroupBy(x => x.Point)
            .Select(g =>
            {
                tolerances.TryGetValue(g.Key, out var tol);
                var oot = tol is null ? 0 : g.Count(x => IsOutOfTolerance(x.WidthMm, x.LengthMm, x.HeightMm, x.VolumeMm3, x.EstimatedWeightG, tol));
                return new MeasurementPointSummary(
                    g.Key,
                    g.Count(),
                    Math.Round(g.Average(x => x.LengthMm), 2),
                    Math.Round(g.Average(x => x.WidthMm), 2),
                    Math.Round(g.Average(x => x.HeightMm), 2),
                    Math.Round(g.Average(x => x.EstimatedWeightG), 2),
                    oot);
            })
            .ToList();
    }

    private static void ApplyMeasurementSummaries(AILiveWindowFeature feature, IReadOnlyList<MeasurementPointSummary> summaries)
    {
        var p1 = summaries.FirstOrDefault(x => x.Point == PointCode.P1);
        var p2 = summaries.FirstOrDefault(x => x.Point == PointCode.P2);
        var p3 = summaries.FirstOrDefault(x => x.Point == PointCode.P3);

        feature.AverageP1Length = p1?.AvgLength;
        feature.AverageP1Width = p1?.AvgWidth;
        feature.AverageP1Height = p1?.AvgHeight;
        feature.AverageP2Length = p2?.AvgLength;
        feature.AverageP2Width = p2?.AvgWidth;
        feature.AverageP2Height = p2?.AvgHeight;
        feature.AverageP3Length = p3?.AvgLength;
        feature.AverageP3Width = p3?.AvgWidth;
        feature.AverageP3Height = p3?.AvgHeight;
        feature.AverageEstimatedWeightG = p3?.AvgWeight ?? p2?.AvgWeight ?? p1?.AvgWeight;
    }

    private async Task<string?> ResolveShiftCodeAsync(DateTime tsUtc, CancellationToken ct)
    {
        var time = TimeOnly.FromDateTime(tsUtc);
        var shifts = await _db.ShiftCalendars.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(ct);

        foreach (var shift in shifts)
        {
            var start = new TimeOnly(shift.StartHour, shift.StartMinute);
            var endDateTime = DateTime.Today.AddHours(shift.StartHour).AddMinutes(shift.StartMinute).AddMinutes(shift.DurationMinutes);
            var end = TimeOnly.FromDateTime(endDateTime);
            var crossesMidnight = shift.DurationMinutes >= 1440 || endDateTime.Date > DateTime.Today;

            if (!crossesMidnight)
            {
                if (time >= start && time < end) return shift.ShiftCode;
            }
            else if (time >= start || time < end)
            {
                return shift.ShiftCode;
            }
        }

        return null;
    }

    private List<AIDataQualityIssue> BuildDataQualityIssues(AILiveWindowFeature feature, LiveWindowSourceTrace trace)
    {
        var issues = new List<AIDataQualityIssue>();
        var policy = GetValidationPolicy();

        if (feature.DataCompletenessScore < policy.MinimumCompletenessScore)
        {
            issues.Add(QualityIssue(feature, "LOW_LIVE_WINDOW_COMPLETENESS", "Low live-window data completeness",
                $"The live feature window has {feature.DataCompletenessScore:P0} of expected signal groups available. Production validation requires at least {policy.MinimumCompletenessScore:P0}.", AISeverity.Warning, null, trace));
        }

        if (!trace.UsesUtcTimestampsOnly)
        {
            issues.Add(QualityIssue(feature, "LIVE_WINDOW_TIMESTAMP_NOT_UTC", "Live-window timestamp is not UTC",
                "Live-window construction requires UTC timestamps for window start/end and all source filtering. Review the request payload and source event timestamps before using this window.", AISeverity.Warning, null, trace));
        }

        if (trace.WindowClampedToRunStart)
        {
            issues.Add(QualityIssue(feature, "LIVE_WINDOW_CLAMPED_TO_RUN_START", "Live window was clamped to run start",
                "The requested live window started before the run start, so the window start was clamped to the run start. Use caution when comparing this partial first window with full 5-minute benchmarks.", AISeverity.Info, null, trace));
        }

        if (trace.ActualWindowMinutes < Math.Min(policy.ConfiguredWindowMinutes, 5) && !trace.WindowClampedToRunStart)
        {
            issues.Add(QualityIssue(feature, "SHORT_LIVE_WINDOW_DURATION", "Live window shorter than configured duration",
                $"The live window covers {trace.ActualWindowMinutes:0.##} minutes, below the configured {policy.ConfiguredWindowMinutes} minute window. Validate source event timing before acting on deviations.", AISeverity.Watch, null, trace));
        }

        foreach (var missing in MissingMetricRules().Where(rule => rule.IsMissing(feature)))
        {
            issues.Add(QualityIssue(feature, $"MISSING_{missing.MetricCode}", missing.Title, missing.Detail, missing.Severity, missing.MetricCode, trace));
        }

        if (feature.ProductsPerHour is null && feature.AverageLineSpeed is null && feature.AverageEncoderSpeed is null)
        {
            issues.Add(QualityIssue(feature, "MISSING_LIVE_PERFORMANCE_SIGNALS", "Missing live performance signals",
                "No products/hour, line speed, or encoder speed is available in this live window. Deviation detection will skip or downgrade performance-related evidence.", AISeverity.Warning, "ACTUAL_PRODUCTS_PER_HOUR", trace));
        }

        if (feature.DefectRatePct is null && feature.RejectRatePct is null)
        {
            issues.Add(QualityIssue(feature, "MISSING_LIVE_QUALITY_SIGNALS", "Missing live quality signals",
                "No defect-rate or reject-rate signal is available in this live window. Quality-related deviations cannot be treated as reliable operational evidence.", AISeverity.Watch, "DEFECT_RATE_PCT", trace));
        }

        if (feature.AverageAmbientTemperature is null && feature.AverageAmbientHumidity is null && feature.AverageDoughTemperature is null)
        {
            issues.Add(QualityIssue(feature, "MISSING_ENVIRONMENT_SIGNALS", "Missing environment and dough-temperature signals",
                "No ambient temperature, ambient humidity, or P1/P2 dough-temperature value was available in this live window. Environment-related hypotheses and recommendations must remain low confidence until these values are collected.", AISeverity.Info, null, trace));
        }

        return issues
            .GroupBy(x => new { x.IssueCode, x.MetricCode })
            .Select(g => g.First())
            .ToList();
    }

    private IEnumerable<MissingMetricRule> MissingMetricRules()
    {
        return new[]
        {
            new MissingMetricRule("OEE_TOTAL", "Missing OEE total", "OEE total is null for this live window; OEE deviations cannot be evaluated from this window.", AISeverity.Watch, f => f.OeeTotal is null),
            new MissingMetricRule("OEE_AVAILABILITY", "Missing OEE availability", "OEE availability is null for this live window; availability evidence is unavailable.", AISeverity.Watch, f => f.OeeAvailability is null),
            new MissingMetricRule("OEE_PERFORMANCE", "Missing OEE performance", "OEE performance is null for this live window; performance evidence is unavailable.", AISeverity.Watch, f => f.OeePerformance is null),
            new MissingMetricRule("OEE_QUALITY", "Missing OEE quality", "OEE quality is null for this live window; OEE quality evidence is unavailable.", AISeverity.Watch, f => f.OeeQuality is null),
            new MissingMetricRule("ACTUAL_PRODUCTS_PER_HOUR", "Missing products/hour", "Products/hour could not be derived from P3 measurements or line telemetry for this live window.", AISeverity.Warning, f => f.ProductsPerHour is null),
            new MissingMetricRule("DEFECT_RATE_PCT", "Missing defect rate", "Defect rate could not be derived because visual defects or a visual reference count were unavailable.", AISeverity.Watch, f => f.DefectRatePct is null),
            new MissingMetricRule("REJECT_RATE_PCT", "Missing reject rate", "Reject rate could not be derived because final measurement/tolerance data was unavailable.", AISeverity.Watch, f => f.RejectRatePct is null),
            new MissingMetricRule("AVERAGE_LINE_SPEED", "Missing average line speed", "Line telemetry did not provide line speed values for this live window.", AISeverity.Watch, f => f.AverageLineSpeed is null),
            new MissingMetricRule("AVERAGE_ENCODER_SPEED", "Missing average encoder speed", "Encoder events did not provide valid non-stopped speed values for this live window.", AISeverity.Watch, f => f.AverageEncoderSpeed is null),
            new MissingMetricRule("SPEED_STABILITY_SCORE", "Missing speed stability score", "Speed stability requires at least two valid encoder-speed samples in the live window.", AISeverity.Info, f => f.SpeedStabilityScore is null),
            new MissingMetricRule("P1_LENGTH", "Missing P1 length", "P1 measurement length is unavailable for this live window.", AISeverity.Info, f => f.AverageP1Length is null),
            new MissingMetricRule("P1_WIDTH", "Missing P1 width", "P1 measurement width is unavailable for this live window.", AISeverity.Info, f => f.AverageP1Width is null),
            new MissingMetricRule("P1_HEIGHT", "Missing P1 height", "P1 measurement height is unavailable for this live window.", AISeverity.Info, f => f.AverageP1Height is null),
            new MissingMetricRule("P2_LENGTH", "Missing P2 length", "P2 measurement length is unavailable for this live window.", AISeverity.Info, f => f.AverageP2Length is null),
            new MissingMetricRule("P2_WIDTH", "Missing P2 width", "P2 measurement width is unavailable for this live window.", AISeverity.Info, f => f.AverageP2Width is null),
            new MissingMetricRule("P2_HEIGHT", "Missing P2 height", "P2 measurement height is unavailable for this live window.", AISeverity.Info, f => f.AverageP2Height is null),
            new MissingMetricRule("P3_LENGTH", "Missing P3 length", "P3 measurement length is unavailable for this live window.", AISeverity.Watch, f => f.AverageP3Length is null),
            new MissingMetricRule("P3_WIDTH", "Missing P3 width", "P3 measurement width is unavailable for this live window.", AISeverity.Watch, f => f.AverageP3Width is null),
            new MissingMetricRule("P3_HEIGHT", "Missing P3 height", "P3 measurement height is unavailable for this live window.", AISeverity.Watch, f => f.AverageP3Height is null),
            new MissingMetricRule("ESTIMATED_WEIGHT_G", "Missing estimated product weight", "Estimated product weight is unavailable from P1/P2/P3 measurements for this live window.", AISeverity.Watch, f => f.AverageEstimatedWeightG is null),
            new MissingMetricRule("BOX_WEIGHT_G", "Missing box weight", "Packaging weight events did not provide box weight values for this live window.", AISeverity.Info, f => f.AverageBoxWeightG is null),
            new MissingMetricRule("PACKAGING_REJECT_RATE", "Missing packaging reject rate", "Packaging load events did not provide products-in-box versus target counts for this live window.", AISeverity.Info, f => f.PackagingRejectRate is null),
            new MissingMetricRule("PROOFER_TEMPERATURE", "Missing proofer temperature", "Line telemetry did not provide proofer temperature values for this live window.", AISeverity.Info, f => f.AverageProoferTemperature is null),
            new MissingMetricRule("PROOFER_TIME", "Missing proofer time", "Line telemetry did not provide proofer time values for this live window.", AISeverity.Info, f => f.AverageProoferTime is null),
            new MissingMetricRule("OVEN_ZONE_1_TEMP", "Missing oven zone 1 temperature", "Line telemetry did not provide oven zone 1 temperature values for this live window.", AISeverity.Info, f => f.AverageOvenZone1Temperature is null),
            new MissingMetricRule("OVEN_ZONE_2_TEMP", "Missing oven zone 2 temperature", "Line telemetry did not provide oven zone 2 temperature values for this live window.", AISeverity.Info, f => f.AverageOvenZone2Temperature is null),
            new MissingMetricRule("OVEN_ZONE_3_TEMP", "Missing oven zone 3 temperature", "Line telemetry did not provide oven zone 3 temperature values for this live window.", AISeverity.Info, f => f.AverageOvenZone3Temperature is null),
            new MissingMetricRule("OVEN_ZONE_4_TEMP", "Missing oven zone 4 temperature", "Line telemetry did not provide oven zone 4 temperature values for this live window.", AISeverity.Info, f => f.AverageOvenZone4Temperature is null),
            new MissingMetricRule("COOLER_TEMPERATURE", "Missing cooler temperature", "Line telemetry did not provide cooler temperature values for this live window.", AISeverity.Info, f => f.AverageCoolerTemperature is null),
            new MissingMetricRule("FREEZER_TEMPERATURE", "Missing freezer temperature", "Line telemetry did not provide freezer temperature values for this live window.", AISeverity.Info, f => f.AverageFreezerTemperature is null),
            new MissingMetricRule("AMBIENT_TEMPERATURE", "Missing ambient temperature", "Line telemetry did not provide ambient temperature values for this live window.", AISeverity.Info, f => f.AverageAmbientTemperature is null),
            new MissingMetricRule("AMBIENT_HUMIDITY", "Missing ambient humidity", "Line telemetry did not provide ambient humidity values for this live window.", AISeverity.Info, f => f.AverageAmbientHumidity is null),
            new MissingMetricRule("DOUGH_TEMPERATURE", "Missing dough temperature", "P1/P2 measurement events did not provide dough temperature values for this live window.", AISeverity.Info, f => f.AverageDoughTemperature is null)
        };
    }

    private AIDataQualityIssue QualityIssue(AILiveWindowFeature feature, string code, string title, string detail, AISeverity severity, string? metricCode, LiveWindowSourceTrace trace)
    {
        return new AIDataQualityIssue
        {
            Id = Guid.NewGuid(),
            RunId = feature.RunId,
            ProductId = feature.ProductId,
            LiveWindowFeatureId = feature.Id,
            IssueCode = code,
            IssueTitle = title,
            IssueDetail = detail,
            Severity = severity,
            Status = "OPEN",
            DataSource = "LIVE_FEATURE_WINDOW",
            MetricCode = metricCode,
            ObservedAtUtc = DateTime.UtcNow,
            EvidenceJson = JsonSerializer.Serialize(new
            {
                feature.WindowStartUtc,
                feature.WindowEndUtc,
                feature.DataCompletenessScore,
                metricCode,
                sourceTrace = trace,
                validationPolicy = GetValidationPolicy(),
                sourceTraceRule = "Counts are calculated from the same UTC window filters used to populate the live-window feature metrics."
            }),
            CreatedAtUtc = DateTime.UtcNow,
            Source = SourceName
        };
    }

    private async Task ReplaceDataQualityIssues(Guid runId, Guid productId, Guid liveWindowFeatureId, IReadOnlyList<AIDataQualityIssue> issues, CancellationToken ct)
    {
        var existing = await _db.AIDataQualityIssues
            .Where(x => x.RunId == runId && x.ProductId == productId && x.LiveWindowFeatureId == liveWindowFeatureId && x.DataSource == "LIVE_FEATURE_WINDOW")
            .ToListAsync(ct);
        _db.AIDataQualityIssues.RemoveRange(existing);
        if (issues.Count > 0) _db.AIDataQualityIssues.AddRange(issues);
    }

    private LiveWindowValidationPolicy GetValidationPolicy()
    {
        var windowMinutes = Math.Clamp(_configuration.GetValue<int?>("Advisor:LiveWindowMinutes") ?? 5, 1, 60);
        var minCompleteness = Math.Clamp(_configuration.GetValue<decimal?>("Advisor:MinLiveWindowCompletenessForProductionValidation") ?? 0.50m, 0m, 1m);
        return new LiveWindowValidationPolicy(
            ConfiguredWindowMinutes: windowMinutes,
            MinimumCompletenessScore: minCompleteness,
            TimestampBasis: "UTC",
            WindowInclusionRule: "Source events are included when TsUtc >= WindowStartUtc and TsUtc <= WindowEndUtc.",
            TimezoneRule: "Incoming DateTime values are normalized to UTC. Shift labels are derived from configured shift calendars, but all live-window storage and filtering remains UTC.",
            MissingMetricRule: "Every null live-window metric that is eligible for deviation detection creates a traceable AIDataQualityIssue with source counts in EvidenceJson.",
            SourceTraceRule: "Each created or force-updated live window returns sourceTrace counts for measurement, defect, prompt, telemetry, encoder, and packaging source records.");
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Local => value.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            _ => value
        };
    }

    private static decimal CalculateCompleteness(AILiveWindowFeature feature)
    {
        var checks = new bool[]
        {
            feature.ProductsPerHour.HasValue || feature.OeeTotal.HasValue,
            feature.AverageLineSpeed.HasValue || feature.AverageEncoderSpeed.HasValue,
            feature.DefectRatePct.HasValue || feature.RejectRatePct.HasValue,
            feature.DowntimeMinutes.HasValue || feature.DowntimeEventsCount.HasValue,
            feature.AverageP1Length.HasValue || feature.AverageP1Width.HasValue || feature.AverageP1Height.HasValue
                || feature.AverageP2Length.HasValue || feature.AverageP2Width.HasValue || feature.AverageP2Height.HasValue
                || feature.AverageP3Length.HasValue || feature.AverageP3Width.HasValue || feature.AverageP3Height.HasValue,
            feature.AverageEstimatedWeightG.HasValue,
            feature.AverageBoxWeightG.HasValue || feature.PackagingRejectRate.HasValue,
            feature.AverageProoferTemperature.HasValue || feature.AverageProoferTime.HasValue,
            feature.AverageOvenZone1Temperature.HasValue || feature.AverageOvenZone2Temperature.HasValue || feature.AverageOvenZone3Temperature.HasValue || feature.AverageOvenZone4Temperature.HasValue,
            feature.AverageCoolerTemperature.HasValue || feature.AverageFreezerTemperature.HasValue,
            feature.AverageAmbientTemperature.HasValue || feature.AverageAmbientHumidity.HasValue || feature.AverageDoughTemperature.HasValue
        };

        return Math.Round(checks.Count(x => x) / (decimal)checks.Length, 2);
    }

    private static decimal? SafeAverage(IEnumerable<decimal?> values)
    {
        var list = values.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 4);
    }

    private static decimal? SafeAverage(IEnumerable<decimal> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 4);
    }

    private static decimal? CalculateCoefficientOfVariation(IReadOnlyList<decimal> values)
    {
        if (values.Count < 2) return null;
        var avg = values.Average();
        if (avg == 0m) return null;
        var variance = values.Select(x => Math.Pow((double)(x - avg), 2)).Average();
        var std = (decimal)Math.Sqrt(variance);
        return Math.Round(std / avg, 4);
    }

    private static bool IsOutOfTolerance(decimal width, decimal length, decimal height, decimal volume, decimal weight, ProductTolerance tol)
    {
        return width < (tol.WidthMinMm ?? decimal.MinValue) || width > (tol.WidthMaxMm ?? decimal.MaxValue)
            || length < (tol.LengthMinMm ?? decimal.MinValue) || length > (tol.LengthMaxMm ?? decimal.MaxValue)
            || height < (tol.HeightMinMm ?? decimal.MinValue) || height > (tol.HeightMaxMm ?? decimal.MaxValue)
            || volume < (tol.VolumeMinMm3 ?? decimal.MinValue) || volume > (tol.VolumeMaxMm3 ?? decimal.MaxValue)
            || weight < (tol.WeightMinG ?? decimal.MinValue) || weight > (tol.WeightMaxG ?? decimal.MaxValue);
    }
}

using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("reports")]
[Authorize(Policy = "OperatorOrAdmin")]
public class IndustrialReportsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly OeeService _oee;

    public IndustrialReportsController(AppDbContext db, OeeService oee)
    {
        _db = db;
        _oee = oee;
    }

    [HttpGet("shifts")]
    public async Task<IActionResult> Shifts([FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null, [FromQuery] int days = 7, [FromQuery] string tz = "Europe/Bucharest")
    {
        days = Math.Clamp(days, 1, 365);
        var tzInfo = ResolveTz(tz);
        var toUtc = NormalizeUtc(to) ?? DateTime.UtcNow;
        var fromUtc = NormalizeUtc(from) ?? toUtc.AddDays(-days);
        if (fromUtc >= toUtc) fromUtc = toUtc.AddDays(-days);

        var schedules = await _db.ShiftCalendars.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.StartHour)
            .ThenBy(x => x.StartMinute)
            .Select(x => new ShiftSchedule(x.ShiftCode, x.ShiftName, x.StartHour, x.StartMinute, x.DurationMinutes, x.SortOrder))
            .ToListAsync();

        if (schedules.Count == 0)
        {
            schedules = new List<ShiftSchedule>
            {
                new("A", "Morning", 6, 0, 480, 10),
                new("B", "Afternoon", 14, 0, 480, 20),
                new("C", "Night", 22, 0, 480, 30),
            };
        }

        var lookbackFromUtc = fromUtc.AddDays(-8);
        var runs = await _db.Runs.AsNoTracking().Include(r => r.Product)
            .Where(r => r.StartUtc <= toUtc && (r.EndUtc ?? toUtc) >= lookbackFromUtc)
            .OrderBy(r => r.StartUtc)
            .Take(20000)
            .ToListAsync();

        var intervals = BuildShiftIntervals(schedules, fromUtc, toUtc, tzInfo)
            .OrderBy(x => x.StartUtc)
            .ToList();

        var items = new List<object>();
        foreach (var interval in intervals)
        {
            var kpi = await ComputeShiftKpi(interval, runs, toUtc);
            var priorOees = new List<decimal>();
            for (var i = 1; i <= 7; i++)
            {
                var prior = interval with
                {
                    StartLocal = interval.StartLocal.AddDays(-i),
                    EndLocal = interval.EndLocal.AddDays(-i),
                    StartUtc = ToUtc(interval.StartLocal.AddDays(-i), tzInfo),
                    EndUtc = ToUtc(interval.EndLocal.AddDays(-i), tzInfo)
                };
                var priorKpi = await ComputeShiftKpi(prior, runs, toUtc);
                if (priorKpi.PlannedSeconds > 0) priorOees.Add(priorKpi.OeeAvg);
            }

            var priorAvg = priorOees.Count > 0 ? Math.Round(priorOees.Average(), 4) : (decimal?)null;
            var delta = priorAvg is null ? (decimal?)null : Math.Round(kpi.OeeAvg - priorAvg.Value, 4);

            items.Add(new
            {
                key = interval.Key,
                shiftCode = interval.Schedule.Code,
                shiftName = interval.Schedule.Name,
                shiftStartUtc = interval.StartUtc,
                shiftEndUtc = interval.EndUtc,
                shiftStartLocal = interval.StartLocal,
                shiftEndLocal = interval.EndLocal,
                runCount = kpi.RunCount,
                plannedMinutes = Math.Round(kpi.PlannedSeconds / 60m, 2),
                oee = kpi.OeeAvg,
                availability = kpi.AvailabilityAvg,
                performance = kpi.PerformanceAvg,
                quality = kpi.QualityAvg,
                defectTotal = kpi.DefectTotal,
                visTotal = kpi.VisTotal,
                defectRate = kpi.VisTotal > 0 ? Math.Round((decimal)kpi.DefectTotal / kpi.VisTotal, 4) : 0m,
                p3Count = kpi.P3Count,
                giveawayKg = kpi.GiveawayKg,
                mixScrapUnits = kpi.MixScrapUnits,
                downtimeMinutes = kpi.DowntimeMinutes,
                topDowntime = kpi.TopDowntime,
                topDefect = kpi.TopDefect,
                prior7SameShiftOee = priorAvg,
                oeeDeltaVsPrior7 = delta,
                trend = delta is null ? "NO_BASELINE" : (delta.Value > 0.005m ? "UP" : (delta.Value < -0.005m ? "DOWN" : "FLAT"))
            });
        }

        return Ok(new { tz, fromUtc, toUtc, shifts = items });
    }

    [HttpGet("run/{runId:guid}/pdf")]
    public async Task<IActionResult> RunPdf(Guid runId)
    {
        var run = await _db.Runs.AsNoTracking().Include(r => r.Product).FirstOrDefaultAsync(r => r.Id == runId);
        if (run is null) return NotFound(new { error = "Run not found" });

        var counts = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId)
            .GroupBy(x => x.Point)
            .Select(g => new { Point = g.Key, Count = g.Count(), AvgWeight = g.Average(x => x.EstimatedWeightG) })
            .ToListAsync();

        int Count(PointCode point) => counts.FirstOrDefault(x => x.Point == point)?.Count ?? 0;
        decimal AvgWeight(PointCode point) => Math.Round(counts.FirstOrDefault(x => x.Point == point)?.AvgWeight ?? 0m, 2);

        var visCounts = await _db.VisualDefectEvents.AsNoTracking()
            .Where(x => x.RunId == runId)
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Defects = g.Sum(x => x.IsDefect ? 1 : 0) })
            .FirstOrDefaultAsync();

        var topDefects = await _db.VisualDefectEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.IsDefect)
            .GroupBy(x => x.DefectType ?? "OTHER")
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(8)
            .ToListAsync();

        var batches = await _db.Batches.AsNoTracking()
            .Where(x => x.RunId == runId)
            .OrderBy(x => x.BatchNumber)
            .Select(x => new { x.BatchNumber, x.Status, x.Disposition, x.MixedAtUtc, x.AddedToLineAtUtc, x.ProofingActualMinutes, x.DiscardAmountKg, x.DiscardReasonCode })
            .ToListAsync();

        var sampleInfo = await _db.WeightSamples.AsNoTracking()
            .Where(x => x.RunId == runId)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Pieces = g.Sum(x => x.PiecesCount), AvgK = g.Average(x => x.ComputedKFactor) })
            .FirstOrDefaultAsync();

        var downtime = await _db.OperatorPrompts.AsNoTracking()
            .Where(x => x.RunId == runId && x.Type == "DOWNTIME_REQUIRED" && x.Status == PromptStatus.Resolved && x.ResolvedAtUtc != null)
            .Select(x => new { x.ReasonCode, x.TriggeredAtUtc, x.ResolvedAtUtc })
            .ToListAsync();

        var downtimeMin = downtime.Sum(x => Math.Max(0, (x.ResolvedAtUtc!.Value - x.TriggeredAtUtc).TotalMinutes));
        var topDowntime = downtime
            .GroupBy(x => string.IsNullOrWhiteSpace(x.ReasonCode) ? "OTHER" : x.ReasonCode!)
            .Select(g => new { Code = g.Key, Minutes = g.Sum(x => Math.Max(0, (x.ResolvedAtUtc!.Value - x.TriggeredAtUtc).TotalMinutes)) })
            .OrderByDescending(x => x.Minutes)
            .Take(5)
            .ToList();

        var oee = await _oee.ComputeRun(runId, 10, "legacy");

        var lines = new List<string>
        {
            $"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}",
            $"Run ID: {run.Id}",
            $"Product: {run.Product?.Code} - {run.Product?.Name}",
            $"Status: {run.Status}",
            $"Operator / Created by: {run.CreatedBy ?? "-"}",
            $"Start UTC: {run.StartUtc:yyyy-MM-dd HH:mm:ss}",
            $"Production end UTC: {(run.ProductionEndUtc?.ToString("yyyy-MM-dd HH:mm:ss") ?? "-")}",
            $"Final close UTC: {(run.EndUtc?.ToString("yyyy-MM-dd HH:mm:ss") ?? "-")}",
            " ",
            "COUNTS AND QUALITY",
            $"P1 count: {Count(PointCode.P1)}   avg weight: {AvgWeight(PointCode.P1)} g",
            $"P2 count: {Count(PointCode.P2)}   avg weight: {AvgWeight(PointCode.P2)} g",
            $"P3 count: {Count(PointCode.P3)}   avg weight: {AvgWeight(PointCode.P3)} g",
            $"VIS total: {visCounts?.Total ?? 0}   defects: {visCounts?.Defects ?? 0}",
            "Top VIS defects: " + (topDefects.Count == 0 ? "none" : string.Join(", ", topDefects.Select(x => $"{x.Code}={x.Count}"))),
            " ",
            "OEE SUMMARY",
            $"Total OEE: {(oee.Ok ? oee.Totals.TotalOee.ToString("0.0000") : "-")}",
            $"Giveaway: {(oee.Ok ? oee.Totals.Extras.GiveawayKg.ToString("0.000") : "-")} kg",
            $"Pre-line scrap: {(oee.Ok ? oee.Totals.Extras.PrelineScrapUnits.ToString("0.00") : "-")} units / EUR {(oee.Ok ? oee.Totals.Extras.PrelineScrapValue.ToString("0.00") : "-")}",
            $"Total loss value: EUR {(oee.Ok ? oee.Totals.Extras.LossMoney.TotalLossCost.ToString("0.00") : "-")}",
            $"Downtime loss: EUR {(oee.Ok ? oee.Totals.Extras.LossMoney.DowntimeLossCost.ToString("0.00") : "-")}   Quality loss: EUR {(oee.Ok ? oee.Totals.Extras.LossMoney.QualityLossCost.ToString("0.00") : "-")}",
            " ",
            "BATCH RECORD",
        };

        if (batches.Count == 0)
            lines.Add("No batches recorded.");
        else
            lines.AddRange(batches.Select(b => $"Batch #{b.BatchNumber}: {b.Status}/{b.Disposition}, mixed {Fmt(b.MixedAtUtc)}, added {Fmt(b.AddedToLineAtUtc)}, proofing {b.ProofingActualMinutes?.ToString() ?? "-"} min, discard {b.DiscardAmountKg?.ToString("0.###") ?? "-"} kg {b.DiscardReasonCode ?? ""}"));

        lines.Add(" ");
        lines.Add("WEIGHT SAMPLES");
        lines.Add($"Sample records: {sampleInfo?.Count ?? 0}, pieces sampled: {sampleInfo?.Pieces ?? 0}, avg K-factor: {sampleInfo?.AvgK?.ToString("0.0000") ?? "-"}");
        lines.Add(" ");
        lines.Add("DOWNTIME SUMMARY");
        lines.Add($"Resolved downtime total: {downtimeMin:0.00} min");
        lines.Add("Top reasons: " + (topDowntime.Count == 0 ? "none" : string.Join(", ", topDowntime.Select(x => $"{x.Code}={x.Minutes:0.0}m"))));
        lines.Add(" ");
        lines.Add("SIGN-OFF");
        lines.Add("Supervisor name/signature: ______________________________  Date: __________");
        lines.Add("QA name/signature:          ______________________________  Date: __________");

        var bytes = SimplePdfService.CreateTextPdf("BAKERY PRODUCTION RUN / BATCH REPORT", lines);
        return File(bytes, "application/pdf", $"run_{runId}_production_report.pdf");
    }



    [HttpGet("giveaway")]
    public async Task<IActionResult> Giveaway([FromQuery] Guid? productId = null, [FromQuery] int days = 30)
    {
        days = Math.Clamp(days, 1, 365);
        var toUtc = DateTime.UtcNow;
        var fromUtc = toUtc.AddDays(-days);

        var runs = await _db.Runs.AsNoTracking()
            .Include(r => r.Product)
            .Where(r => r.StartUtc >= fromUtc && r.StartUtc <= toUtc)
            .Where(r => productId == null || r.ProductId == productId.Value)
            .OrderBy(r => r.StartUtc)
            .Take(1000)
            .ToListAsync();

        var items = new List<object>();
        foreach (var run in runs)
        {
            var countsEnd = run.EndUtc ?? DateTime.UtcNow;
            var tolerance = await _db.ProductTolerances.AsNoTracking()
                .Where(x => x.ProductId == run.ProductId && x.Point == PointCode.P3)
                .Select(x => new { x.WeightMinG, x.WeightMaxG })
                .FirstOrDefaultAsync();

            var weights = await _db.MeasurementEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && x.Point == PointCode.P3 && x.TsUtc >= run.StartUtc && x.TsUtc <= countsEnd)
                .Select(x => x.EstimatedWeightG)
                .ToListAsync();

            if (weights.Count == 0) continue;
            var max = tolerance?.WeightMaxG ?? 0m;
            var min = tolerance?.WeightMinG ?? 0m;
            var avg = weights.Average();
            var giveawayG = max > 0 ? weights.Sum(w => Math.Max(0m, w - max)) : 0m;
            var giveawayKg = giveawayG / 1000m;
            var giveawayCost = run.Product?.ValuePerUnit is > 0 && run.Product?.NominalUnitWeightG_P3 is > 0
                ? (giveawayG / run.Product.NominalUnitWeightG_P3.Value) * run.Product.ValuePerUnit.Value
                : 0m;

            items.Add(new
            {
                runId = run.Id,
                productId = run.ProductId,
                product = new { run.ProductId, code = run.Product?.Code, name = run.Product?.Name },
                startUtc = run.StartUtc,
                plannedEndUtc = run.ProductionEndUtc ?? run.EndUtc,
                p3Count = weights.Count,
                avgP3WeightG = Math.Round(avg, 2),
                toleranceMinG = min,
                toleranceMaxG = max,
                giveawayKg = Math.Round(giveawayKg, 3),
                giveawayCost = Math.Round(giveawayCost, 2),
                status = max > 0 && avg > max ? "OVER_TARGET" : "OK"
            });
        }

        return Ok(new { fromUtc, toUtc, productId, items });
    }

    [HttpGet("recipe-compliance")]
    public async Task<IActionResult> RecipeCompliance([FromQuery] Guid? productId = null, [FromQuery] int days = 30)
    {
        days = Math.Clamp(days, 1, 365);
        var toUtc = DateTime.UtcNow;
        var fromUtc = toUtc.AddDays(-days);

        var runs = await _db.Runs.AsNoTracking()
            .Where(r => r.StartUtc >= fromUtc && r.StartUtc <= toUtc)
            .Where(r => productId == null || r.ProductId == productId.Value)
            .Select(r => new { r.Id, r.ProductId, r.StartUtc })
            .ToListAsync();
        var runIds = runs.Select(r => r.Id).ToHashSet();
        var runProduct = runs.ToDictionary(r => r.Id, r => r.ProductId);

        var recipes = await _db.ProductRecipes.AsNoTracking()
            .Where(r => r.IsCurrent && (productId == null || r.ProductId == productId.Value))
            .Select(r => new { r.Id, r.ProductId, r.Version })
            .ToListAsync();
        var latestRecipes = recipes.GroupBy(r => r.ProductId).Select(g => g.OrderByDescending(x => x.Version).First()).ToList();
        var latestRecipeIds = latestRecipes.Select(r => r.Id).ToList();
        var recipeProduct = latestRecipes.ToDictionary(r => r.Id, r => r.ProductId);

        var standardLines = await _db.RecipeIngredients.AsNoTracking()
            .Where(x => latestRecipeIds.Contains(x.RecipeId))
            .Select(x => new { x.RecipeId, x.IngredientId, x.Quantity, x.Unit })
            .ToListAsync();
        var standardByProductIngredient = standardLines
            .Where(x => recipeProduct.ContainsKey(x.RecipeId))
            .ToDictionary(x => (recipeProduct[x.RecipeId], x.IngredientId), x => new { x.Quantity, x.Unit });

        var actual = await _db.BatchRecipeIngredients.AsNoTracking()
            .Include(x => x.Batch)
            .Include(x => x.Ingredient)
            .Where(x => x.Batch != null && runIds.Contains(x.Batch.RunId) && !x.IsRemoved)
            .Select(x => new { x.BatchId, RunId = x.Batch!.RunId, x.IngredientId, IngredientCode = x.Ingredient!.Code, IngredientName = x.Ingredient!.Name, x.Quantity, x.Unit })
            .ToListAsync();

        var deviations = new List<(Guid ingredientId, string code, string name, Guid batchId, decimal deviationPct, decimal standardQty, decimal actualQty)>();
        foreach (var a in actual)
        {
            if (!runProduct.TryGetValue(a.RunId, out var pId)) continue;
            if (!standardByProductIngredient.TryGetValue((pId, a.IngredientId), out var std)) continue;
            if (std.Quantity == 0) continue;
            if (!string.Equals(std.Unit, a.Unit, StringComparison.OrdinalIgnoreCase)) continue;
            var dev = ((a.Quantity - std.Quantity) / std.Quantity) * 100m;
            deviations.Add((a.IngredientId, a.IngredientCode, a.IngredientName, a.BatchId, dev, std.Quantity, a.Quantity));
        }

        var items = deviations.GroupBy(x => new { x.ingredientId, x.code, x.name })
            .Select(g =>
            {
                var vals = g.Select(x => x.deviationPct).ToList();
                var mean = vals.Average();
                var variance = vals.Count > 1 ? vals.Sum(v => (v - mean) * (v - mean)) / (vals.Count - 1) : 0m;
                var worst = g.OrderByDescending(x => Math.Abs(x.deviationPct)).First();
                return new
                {
                    ingredientId = g.Key.ingredientId,
                    ingredientCode = g.Key.code,
                    ingredientName = g.Key.name,
                    sampleCount = vals.Count,
                    meanDeviationPct = Math.Round(mean, 2),
                    stddevDeviationPct = Math.Round((decimal)Math.Sqrt((double)variance), 2),
                    worstBatchId = worst.batchId,
                    worstDeviationPct = Math.Round(worst.deviationPct, 2),
                    standardQty = Math.Round(worst.standardQty, 3),
                    worstActualQty = Math.Round(worst.actualQty, 3)
                };
            })
            .OrderByDescending(x => Math.Abs(x.meanDeviationPct))
            .ToList();

        return Ok(new { fromUtc, toUtc, productId, items });
    }

    [HttpGet("product-benchmark/{productId:guid}")]
    public async Task<IActionResult> ProductBenchmark(Guid productId, [FromQuery] int days = 90)
    {
        days = Math.Clamp(days, 1, 365);
        var toUtc = DateTime.UtcNow;
        var fromUtc = toUtc.AddDays(-days);
        var product = await _db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId);
        if (product is null) return NotFound(new { error = "Product not found" });

        var runs = await _db.Runs.AsNoTracking()
            .Where(r => r.ProductId == productId && r.StartUtc >= fromUtc && r.StartUtc <= toUtc)
            .OrderBy(r => r.StartUtc)
            .Take(500)
            .Select(r => new { r.Id, r.StartUtc, r.ProductionEndUtc, r.EndUtc, r.Status })
            .ToListAsync();

        var raw = new List<(Guid runId, DateTime startUtc, RunStatus status, decimal durationMinutes, decimal oee, decimal availability, decimal performance, decimal quality, decimal defectRate, int defectTotal, int visTotal, decimal giveawayKg, decimal mixScrapUnits, string? topDefectCode, int topDefectCount)>();
        foreach (var run in runs)
        {
            var oee = await _oee.ComputeRun(run.Id, 10, "legacy");
            var vis = await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id)
                .GroupBy(_ => 1)
                .Select(g => new { Total = g.Count(), Defects = g.Sum(x => x.IsDefect ? 1 : 0) })
                .FirstOrDefaultAsync();
            var topDefect = await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && x.IsDefect)
                .GroupBy(x => x.DefectType ?? "OTHER")
                .Select(g => new { code = g.Key, count = g.Count() })
                .OrderByDescending(x => x.count)
                .FirstOrDefaultAsync();

            raw.Add((
                runId: run.Id,
                startUtc: run.StartUtc,
                status: run.Status,
                durationMinutes: Math.Round((decimal)(((run.ProductionEndUtc ?? run.EndUtc ?? DateTime.UtcNow) - run.StartUtc).TotalMinutes), 2),
                oee: oee.Ok ? oee.Totals.TotalOee : 0m,
                availability: oee.Ok && oee.Totals.Segments.Count > 0 ? Math.Round(oee.Totals.Segments.Average(s => s.Availability), 4) : 0m,
                performance: oee.Ok && oee.Totals.Segments.Count > 0 ? Math.Round(oee.Totals.Segments.Average(s => s.Performance), 4) : 0m,
                quality: oee.Ok && oee.Totals.Segments.Count > 0 ? Math.Round(oee.Totals.Segments.Average(s => s.Quality), 4) : 0m,
                defectRate: vis is not null && vis.Total > 0 ? Math.Round((decimal)vis.Defects / vis.Total, 4) : 0m,
                defectTotal: vis?.Defects ?? 0,
                visTotal: vis?.Total ?? 0,
                giveawayKg: oee.Ok ? oee.Totals.Extras.GiveawayKg : 0m,
                mixScrapUnits: oee.Ok ? oee.Totals.Extras.PrelineScrapUnits : 0m,
                topDefectCode: topDefect?.code,
                topDefectCount: topDefect?.count ?? 0));
        }

        var items = raw.Select((x, idx) =>
        {
            var window = raw.Skip(Math.Max(0, idx - 4)).Take(idx - Math.Max(0, idx - 4) + 1).Select(i => i.oee).ToList();
            return new
            {
                x.runId,
                x.startUtc,
                status = x.status.ToString(),
                x.durationMinutes,
                x.oee,
                x.availability,
                x.performance,
                x.quality,
                x.defectRate,
                x.defectTotal,
                x.visTotal,
                x.giveawayKg,
                x.mixScrapUnits,
                topDefect = x.topDefectCode is null ? null : new { code = x.topDefectCode, count = x.topDefectCount },
                rolling5RunOee = window.Count > 0 ? Math.Round(window.Average(), 4) : 0m
            };
        }).ToList();

        return Ok(new { fromUtc, toUtc, product = new { product.Id, product.Code, product.Name }, items });
    }

    private async Task<ShiftKpi> ComputeShiftKpi(ShiftInterval interval, IReadOnlyList<Run> preloadedRuns, DateTime nowUtc)
    {
        var overlapRuns = preloadedRuns
            .Where(r => r.StartUtc < interval.EndUtc && (r.EndUtc ?? nowUtc) > interval.StartUtc)
            .ToList();

        decimal plannedSecSum = 0m;
        decimal oeeWeighted = 0m;
        decimal availabilityWeighted = 0m;
        decimal performanceWeighted = 0m;
        decimal qualityWeighted = 0m;
        decimal giveawayKg = 0m;
        decimal mixScrapUnits = 0m;

        foreach (var run in overlapRuns)
        {
            var runPlannedEnd = run.ProductionEndUtc ?? (run.EndUtc ?? nowUtc);
            var runCountsEnd = run.EndUtc ?? nowUtc;
            var winFrom = Max(interval.StartUtc, run.StartUtc);
            var winPlannedEnd = Min(interval.EndUtc, runPlannedEnd);
            var winCountsEnd = Min(interval.EndUtc, runCountsEnd);
            if (winPlannedEnd <= winFrom) continue;

            var plannedSec = (decimal)(winPlannedEnd - winFrom).TotalSeconds;
            if (plannedSec <= 0) continue;

            var w = await _oee.ComputeWindow(run.Id, winFrom, winPlannedEnd, winCountsEnd);
            plannedSecSum += plannedSec;
            oeeWeighted += w.TotalOee * plannedSec;
            availabilityWeighted += (w.Segments.Count > 0 ? w.Segments.Average(s => s.Availability) : 0m) * plannedSec;
            performanceWeighted += (w.Segments.Count > 0 ? w.Segments.Average(s => s.Performance) : 0m) * plannedSec;
            qualityWeighted += (w.Segments.Count > 0 ? w.Segments.Average(s => s.Quality) : 0m) * plannedSec;
            giveawayKg += w.Extras.GiveawayKg;
            mixScrapUnits += w.Extras.PrelineScrapUnits;
        }

        var runIds = overlapRuns.Select(r => r.Id).ToList();
        var visTotal = 0;
        var defectTotal = 0;
        var p3Count = 0;
        List<object> topDefects = new();
        List<object> topDowntime = new();
        decimal downtimeMinutes = 0m;

        if (runIds.Count > 0)
        {
            var visCounts = await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => runIds.Contains(x.RunId) && x.TsUtc >= interval.StartUtc && x.TsUtc < interval.EndUtc)
                .GroupBy(_ => 1)
                .Select(g => new { Total = g.Count(), Defects = g.Sum(x => x.IsDefect ? 1 : 0) })
                .FirstOrDefaultAsync();
            visTotal = visCounts?.Total ?? 0;
            defectTotal = visCounts?.Defects ?? 0;

            var defectGroups = await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => runIds.Contains(x.RunId) && x.IsDefect && x.TsUtc >= interval.StartUtc && x.TsUtc < interval.EndUtc)
                .GroupBy(x => x.DefectType ?? "OTHER")
                .Select(g => new { Code = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .Take(3)
                .ToListAsync();
            topDefects = defectGroups.Select(x => (object)new { code = x.Code, count = x.Count }).ToList();

            p3Count = await _db.MeasurementEvents.AsNoTracking()
                .Where(x => runIds.Contains(x.RunId) && x.Point == PointCode.P3 && x.TsUtc >= interval.StartUtc && x.TsUtc < interval.EndUtc)
                .CountAsync();

            var prompts = await _db.OperatorPrompts.AsNoTracking()
                .Where(x => runIds.Contains(x.RunId) && x.Type == "DOWNTIME_REQUIRED" && x.Status == PromptStatus.Resolved && x.ResolvedAtUtc != null)
                .Where(x => x.TriggeredAtUtc < interval.EndUtc && x.ResolvedAtUtc > interval.StartUtc)
                .Select(x => new { x.ReasonCode, x.TriggeredAtUtc, x.ResolvedAtUtc })
                .ToListAsync();

            var down = new Dictionary<string, decimal>();
            foreach (var prompt in prompts)
            {
                var reason = string.IsNullOrWhiteSpace(prompt.ReasonCode) ? "OTHER" : prompt.ReasonCode!;
                var s = Max(prompt.TriggeredAtUtc, interval.StartUtc);
                var e = Min(prompt.ResolvedAtUtc!.Value, interval.EndUtc);
                var min = Math.Max(0m, (decimal)(e - s).TotalMinutes);
                downtimeMinutes += min;
                down[reason] = down.TryGetValue(reason, out var existing) ? existing + min : min;
            }
            topDowntime = down.OrderByDescending(x => x.Value).Take(3).Select(x => (object)new { code = x.Key, minutes = Math.Round(x.Value, 2) }).ToList();
        }

        return new ShiftKpi(
            RunCount: overlapRuns.Count,
            PlannedSeconds: plannedSecSum,
            OeeAvg: plannedSecSum > 0 ? Math.Round(oeeWeighted / plannedSecSum, 4) : 0m,
            AvailabilityAvg: plannedSecSum > 0 ? Math.Round(availabilityWeighted / plannedSecSum, 4) : 0m,
            PerformanceAvg: plannedSecSum > 0 ? Math.Round(performanceWeighted / plannedSecSum, 4) : 0m,
            QualityAvg: plannedSecSum > 0 ? Math.Round(qualityWeighted / plannedSecSum, 4) : 0m,
            DefectTotal: defectTotal,
            VisTotal: visTotal,
            P3Count: p3Count,
            GiveawayKg: Math.Round(giveawayKg, 3),
            MixScrapUnits: Math.Round(mixScrapUnits, 2),
            DowntimeMinutes: Math.Round(downtimeMinutes, 2),
            TopDowntime: topDowntime,
            TopDefect: topDefects.FirstOrDefault()
        );
    }

    private static List<ShiftInterval> BuildShiftIntervals(IReadOnlyList<ShiftSchedule> schedules, DateTime fromUtc, DateTime toUtc, TimeZoneInfo tzInfo)
    {
        var fromLocal = TimeZoneInfo.ConvertTimeFromUtc(fromUtc, tzInfo).Date.AddDays(-1);
        var toLocal = TimeZoneInfo.ConvertTimeFromUtc(toUtc, tzInfo).Date.AddDays(1);
        var list = new List<ShiftInterval>();

        for (var day = fromLocal; day <= toLocal; day = day.AddDays(1))
        {
            foreach (var schedule in schedules)
            {
                var startLocal = new DateTime(day.Year, day.Month, day.Day, schedule.StartHour, schedule.StartMinute, 0);
                var endLocal = startLocal.AddMinutes(schedule.DurationMinutes);
                var startUtc = ToUtc(startLocal, tzInfo);
                var endUtc = ToUtc(endLocal, tzInfo);
                if (endUtc <= fromUtc || startUtc >= toUtc) continue;
                var key = $"{startLocal:yyyy-MM-dd}-{schedule.Code}";
                list.Add(new ShiftInterval(key, schedule, startLocal, endLocal, startUtc, endUtc));
            }
        }

        return list;
    }

    private static TimeZoneInfo ResolveTz(string tz)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(tz); }
        catch { return TimeZoneInfo.Utc; }
    }

    private static DateTime ToUtc(DateTime local, TimeZoneInfo tzInfo)
        => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tzInfo);

    private static DateTime? NormalizeUtc(DateTime? value)
    {
        if (value is null) return null;
        return value.Value.Kind == DateTimeKind.Utc
            ? value.Value
            : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);
    }

    private static DateTime Max(DateTime a, DateTime b) => a >= b ? a : b;
    private static DateTime Min(DateTime a, DateTime b) => a <= b ? a : b;
    private static string Fmt(DateTime? value) => value?.ToString("yyyy-MM-dd HH:mm") ?? "-";

    private record ShiftSchedule(string Code, string Name, int StartHour, int StartMinute, int DurationMinutes, int SortOrder);
    private record ShiftInterval(string Key, ShiftSchedule Schedule, DateTime StartLocal, DateTime EndLocal, DateTime StartUtc, DateTime EndUtc);
    private record ShiftKpi(int RunCount, decimal PlannedSeconds, decimal OeeAvg, decimal AvailabilityAvg, decimal PerformanceAvg, decimal QualityAvg, int DefectTotal, int VisTotal, int P3Count, decimal GiveawayKg, decimal MixScrapUnits, decimal DowntimeMinutes, List<object> TopDowntime, object? TopDefect);
}

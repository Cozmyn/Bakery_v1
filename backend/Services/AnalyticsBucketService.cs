using System.Text.Json;
using System.Security.Cryptography;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Builds and persists the 20-minute live reporting rollup.
/// P1 defines the bucket and source production cohort. P2 and VIS are mapped
/// to that same P1 PieceSeqIndex range. P3 is aligned to the downstream VIS/manual-sort
/// flow, and packaging is derived only from P3Count / ProductsPerBox plus actual
/// chronological box weights. This remains reporting/advisory-only.
/// </summary>
public class AnalyticsBucketService
{
    private readonly AppDbContext _db;
    private readonly JsonSerializerOptions _json;

    // EF Core cannot project tuple literals inside expression trees (CS8143).
    // Use a simple DTO for P3 event projections.
    private sealed class P3EventRow
    {
        public Guid Id { get; set; }
        public decimal W { get; set; }
        public decimal L { get; set; }
        public decimal H { get; set; }
        public decimal Wt { get; set; }
        public decimal VolMm3 { get; set; }
    }

    public AnalyticsBucketService(AppDbContext db)
    {
        _db = db;
        _json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    }

    private static int? TryReadSeed(string json)
    {
        try
        {
            var el = JsonSerializer.Deserialize<JsonElement>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("seed", out var s) && s.ValueKind == JsonValueKind.Number)
                return s.GetInt32();
        }
        catch { }
        return null;
    }

    private static int StableRandomPos(Guid measurementId, int seed, int positions)
    {
        // Stable pseudo-random position per measurement (prevents jitter as new measurements arrive).
        Span<byte> bytes = stackalloc byte[16];
        measurementId.TryWriteBytes(bytes);
        unchecked
        {
            uint h = (uint)seed;
            foreach (var b in bytes)
                h = (h * 16777619u) ^ b;
            return (int)(h % (uint)positions) + 1;
        }
    }

    private static bool JsonHasProperty(string json, string propertyName)
    {
        try
        {
            var el = JsonSerializer.Deserialize<JsonElement>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return el.ValueKind == JsonValueKind.Object && el.TryGetProperty(propertyName, out _);
        }
        catch { return false; }
    }

    private static decimal? AvgOrNull(IEnumerable<decimal?> values)
    {
        var xs = values.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        return xs.Count == 0 ? null : Math.Round(xs.Average(), 2);
    }

    private async Task<LiveBucketProcessContext> BuildProcessContext(Guid runId, DateTime startUtc, DateTime endUtc, CancellationToken ct = default)
    {
        var telemetry = await _db.LineTelemetryEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= startUtc && x.TsUtc < endUtc)
            .ToListAsync(ct);

        var encoders = await _db.EncoderEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.TsUtc >= startUtc && x.TsUtc < endUtc)
            .ToListAsync(ct);

        return new LiveBucketProcessContext(
            AvgOrNull(telemetry.Select(x => x.ProoferTemperatureC)),
            AvgOrNull(telemetry.Select(x => x.ProoferTimeMinutes)),
            AvgOrNull(telemetry.Select(x => x.OvenZone1TemperatureC)),
            AvgOrNull(telemetry.Select(x => x.OvenZone2TemperatureC)),
            AvgOrNull(telemetry.Select(x => x.OvenZone3TemperatureC)),
            AvgOrNull(telemetry.Select(x => x.OvenZone4TemperatureC)),
            AvgOrNull(telemetry.Select(x => x.CoolerTemperatureC)),
            AvgOrNull(telemetry.Select(x => x.FreezerTemperatureC)),
            AvgOrNull(telemetry.Select(x => x.AmbientTemperatureC)),
            AvgOrNull(telemetry.Select(x => x.AmbientHumidityPct)),
            AvgOrNull(telemetry.Select(x => x.LineSpeedMps)),
            encoders.Count == 0 ? null : Math.Round(encoders.Average(x => x.SpeedMps), 2));
    }

    public async Task<List<AnalyticsBucket20>> EnsureBuckets20(Guid runId, int bucketMinutes = 20, CancellationToken ct = default)
    {
        // Calculation contract for the live 20-minute bucket page:
        // - P1 time bucket defines the source production cohort.
        // - P2 and VIS use the same P1 piece sequence range, not independent wall-clock windows.
        // - P3 follows the downstream VIS/manual-sort flow.
        // - Packaging is derived from P3Count / ProductsPerBox; never from an independent packaging time window.
        bucketMinutes = Math.Clamp(bucketMinutes, 5, 60);

        var run = await _db.Runs.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, ct);
        if (run is null) return new List<AnalyticsBucket20>();

        // Determine positions (line slots) from P1 data.
        // EF Core (Npgsql) does not translate DefaultIfEmpty() in scalar Max() projections reliably.
        // Max() ignores NULLs in SQL, so compute nullable max and coalesce.
        var maxPos = (await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.Point == PointCode.P1)
            .MaxAsync(x => x.PosInRow, ct)) ?? 0;
        var positions = Math.Max(1, maxPos);

        // Per-product travel-time heuristic (VIS -> P3)
        var product = await _db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == run.ProductId, ct);
        var processLimits = await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == run.ProductId, ct);
        var visToP3Minutes = Math.Clamp(product?.VisToP3Minutes ?? 35, 1, 24 * 60);
        var targetPiecesPerHour = processLimits?.ProductsPerHourTarget;
        var allBoxWeightRows = await _db.PackagingWeightEvents.AsNoTracking()
            .Where(x => x.RunId == runId)
            .OrderBy(x => x.TsUtc)
            .Select(x => new { x.TsUtc, x.WeightG })
            .ToListAsync(ct);
        var allBoxWeights = allBoxWeightRows.Select(x => new LiveBucketBoxWeight(x.TsUtc, x.WeightG)).ToList();

        var from = run.StartUtc;
        var to = (run.EndUtc ?? DateTime.UtcNow);

        // Build candidate bucket starts based on P1 row timestamps (cheap).
        var p1Rows = await _db.MeasurementEvents.AsNoTracking()
            .Where(x => x.RunId == runId && x.Point == PointCode.P1 && x.RowIndex != null && x.TsUtc >= from && x.TsUtc <= to)
            .GroupBy(x => x.RowIndex)
            .Select(g => g.Min(x => x.TsUtc))
            .ToListAsync(ct);

        if (p1Rows.Count == 0) return new List<AnalyticsBucket20>();

        var bucketStarts = p1Rows
            .Select(ts => TimeHelpers.FloorToRunBucket(run.StartUtc, ts, bucketMinutes))
            .Distinct()
            .OrderBy(ts => ts)
            .ToList();

        // Persist buckets including the current in-progress bucket.
        // IsFinal is set only when run is closed and the corresponding downstream windows are expected to have completed.
        var now = DateTime.UtcNow;
        var allowUntil = (run.EndUtc ?? now);

        // Upsert per bucket.
        foreach (var bStart in bucketStarts)
        {
            var bEnd = bStart.AddMinutes(bucketMinutes);

            var existing = await _db.AnalyticsBuckets20.FirstOrDefaultAsync(x => x.RunId == runId && x.BucketStartUtc == bStart, ct);
            // Existing final buckets from older builds may not contain live packaging fields;
            // recompute them once so the report contract is upgraded without a schema migration.
            if (existing is not null && existing.IsFinal && JsonHasProperty(existing.P3Json, "packaging"))
                continue;

            // Pull P1 events in bucket.
            var p1Events = await _db.MeasurementEvents.AsNoTracking()
                .Where(x => x.RunId == runId && x.Point == PointCode.P1 && x.PosInRow != null)
                .Where(x => x.TsUtc >= bStart && x.TsUtc < bEnd)
                .Select(x => new { pos = x.PosInRow!.Value, x.PieceSeqIndex, x.WidthMm, x.LengthMm, x.HeightMm, x.VolumeMm3, x.EstimatedWeightG })
                .ToListAsync(ct);

            if (p1Events.Count == 0)
            {
                // Nothing in this bucket; don't persist empty buckets.
                continue;
            }

            var p1StartPiece = p1Events.Min(x => x.PieceSeqIndex);
            var p1EndPiece = p1Events.Max(x => x.PieceSeqIndex);
            var p1Count = p1Events.Count;

            static decimal Mean(IEnumerable<decimal> xs) => xs.Any() ? xs.Average() : 0m;

            var p1PerPos = Enumerable.Range(1, positions)
                .Select(pos =>
                {
                    var xs = p1Events.Where(e => e.pos == pos).ToList();
                    return new
                    {
                        pos,
                        widthMm = Math.Round(Mean(xs.Select(e => e.WidthMm)), 2),
                        lengthMm = Math.Round(Mean(xs.Select(e => e.LengthMm)), 2),
                        heightMm = Math.Round(Mean(xs.Select(e => e.HeightMm)), 2),
                        weightG = Math.Round(Mean(xs.Select(e => e.EstimatedWeightG)), 2),
                        volumeL = Math.Round(Mean(xs.Select(e => (decimal)e.VolumeMm3)) / 1_000_000m, 4),
                        count = xs.Count
                    };
                })
                .ToList();

            // Pull P2 by strict counted piece range.
            var p2Events = await _db.MeasurementEvents.AsNoTracking()
                .Where(x => x.RunId == runId && x.Point == PointCode.P2 && x.PosInRow != null)
                .Where(x => x.PieceSeqIndex >= p1StartPiece && x.PieceSeqIndex <= p1EndPiece)
                .Select(x => new { pos = x.PosInRow!.Value, x.TsUtc, x.WidthMm, x.LengthMm, x.HeightMm, x.VolumeMm3, x.EstimatedWeightG })
                .ToListAsync(ct);

            var p2Count = p2Events.Count;

            var p2FirstUtc = p2Events.Count > 0 ? p2Events.Min(x => x.TsUtc) : (DateTime?)null;
            var p2LastUtc = p2Events.Count > 0 ? p2Events.Max(x => x.TsUtc) : (DateTime?)null;

            var p2PerPos = Enumerable.Range(1, positions)
                .Select(pos =>
                {
                    var xs = p2Events.Where(e => e.pos == pos).ToList();
                    return new
                    {
                        pos,
                        widthMm = Math.Round(Mean(xs.Select(e => e.WidthMm)), 2),
                        lengthMm = Math.Round(Mean(xs.Select(e => e.LengthMm)), 2),
                        heightMm = Math.Round(Mean(xs.Select(e => e.HeightMm)), 2),
                        weightG = Math.Round(Mean(xs.Select(e => e.EstimatedWeightG)), 2),
                        volumeL = Math.Round(Mean(xs.Select(e => (decimal)e.VolumeMm3)) / 1_000_000m, 4),
                        count = xs.Count
                    };
                })
                .ToList();

            // VIS: pull all events in strict piece range for timing and pareto.
            var visAll = await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => x.RunId == runId)
                .Where(x => x.PieceSeqIndex >= p1StartPiece && x.PieceSeqIndex <= p1EndPiece)
                .Select(x => new { x.TsUtc, x.IsDefect, x.DefectType })
                .ToListAsync(ct);

            var visFirstUtc = visAll.Count > 0 ? visAll.Min(x => x.TsUtc) : (DateTime?)null;
            var visLastUtc = visAll.Count > 0 ? visAll.Max(x => x.TsUtc) : (DateTime?)null;

            var visDefects = visAll.Where(x => x.IsDefect)
                .GroupBy(x => x.DefectType)
                .Select(g => new { defectType = g.Key, count = g.Count() })
                .ToList();

            var totalDefects = visDefects.Sum(x => x.count);
            var pareto = visDefects
                .OrderByDescending(x => x.count)
                .ThenBy(x => x.defectType)
                .Select(x => new { x.defectType, x.count, pct = totalDefects > 0 ? Math.Round((decimal)x.count / totalDefects, 4) : 0m })
                .ToList();

            // P3: time window derived from VIS for this bucket (no tolerance inside buckets).
            DateTime? p3StartUtc = null;
            DateTime? p3EndUtc = null;

            List<P3EventRow> p3Events;
            if (visFirstUtc.HasValue && visLastUtc.HasValue)
            {
                p3StartUtc = visFirstUtc.Value.AddMinutes(visToP3Minutes);
                p3EndUtc = visLastUtc.Value.AddMinutes(visToP3Minutes);

                p3Events = await _db.MeasurementEvents.AsNoTracking()
                    .Where(x => x.RunId == runId && x.Point == PointCode.P3)
                    .Where(x => x.TsUtc >= p3StartUtc.Value && x.TsUtc <= p3EndUtc.Value)
                    .OrderBy(x => x.TsUtc)
                    .Select(x => new P3EventRow
                    {
                        Id = x.Id,
                        W = x.WidthMm,
                        L = x.LengthMm,
                        H = x.HeightMm,
                        Wt = x.EstimatedWeightG,
                        VolMm3 = x.VolumeMm3
                    })
                    .ToListAsync(ct);
            }
            else
            {
                p3Events = new List<P3EventRow>();
            }

            // Seed is stored in P3Json to keep stable across refreshes and for reporting.
            var seed = existing is not null ? TryReadSeed(existing.P3Json) : null;
            var p3Seed = seed ?? RandomNumberGenerator.GetInt32(1, int.MaxValue);

            var sums = new (decimal w, decimal l, decimal h, decimal wt, decimal volMm3, int c)[positions + 1];
            foreach (var e in p3Events)
            {
                var pos = StableRandomPos(e.Id, p3Seed, positions);
                sums[pos].w += e.W;
                sums[pos].l += e.L;
                sums[pos].h += e.H;
                sums[pos].wt += e.Wt;
                sums[pos].volMm3 += e.VolMm3;
                sums[pos].c += 1;
            }

            // Overall means as fallback for empty positions.
            var overallW = Mean(p3Events.Select(x => x.W));
            var overallL = Mean(p3Events.Select(x => x.L));
            var overallH = Mean(p3Events.Select(x => x.H));
            var overallWt = Mean(p3Events.Select(x => x.Wt));
            var overallVolL = Mean(p3Events.Select(x => x.VolMm3)) / 1_000_000m;

            var p3PerPos = Enumerable.Range(1, positions)
                .Select(pos =>
                {
                    var c = sums[pos].c;
                    if (c <= 0)
                    {
                        return new
                        {
                            pos,
                            widthMm = Math.Round(overallW, 2),
                            lengthMm = Math.Round(overallL, 2),
                            heightMm = Math.Round(overallH, 2),
                            weightG = Math.Round(overallWt, 2),
                            volumeL = Math.Round(overallVolL, 4),
                            count = 0
                        };
                    }

                    return new
                    {
                        pos,
                        widthMm = Math.Round(sums[pos].w / c, 2),
                        lengthMm = Math.Round(sums[pos].l / c, 2),
                        heightMm = Math.Round(sums[pos].h / c, 2),
                        weightG = Math.Round(sums[pos].wt / c, 2),
                        volumeL = Math.Round((sums[pos].volMm3 / c) / 1_000_000m, 4),
                        count = c
                    };
                })
                .ToList();

            var visCount = visAll.Count;
            var p3Count = p3Events.Count;
            var manualSortLossCount = visCount - p3Count;
            var manualSortLossPct = visCount > 0 ? Math.Round(manualSortLossCount / (decimal)visCount * 100m, 2) : (decimal?)null;
            var p3ProductsBeforeCohort = p3StartUtc.HasValue
                ? await _db.MeasurementEvents.AsNoTracking().CountAsync(x => x.RunId == runId && x.Point == PointCode.P3 && x.TsUtc < p3StartUtc.Value, ct)
                : 0;
            var productsPerBoxForSkip = processLimits?.PackProductsPerBoxTarget is decimal ppb && ppb > 0m ? Math.Max(1, (int)Math.Floor(ppb)) : (int?)null;
            var priorFullBoxOffset = productsPerBoxForSkip.HasValue ? Math.Max(0, p3ProductsBeforeCohort / productsPerBoxForSkip.Value) : 0;
            var expectedFullBoxesForSelection = productsPerBoxForSkip.HasValue ? Math.Max(0, p3Count / productsPerBoxForSkip.Value) : 0;
            var selectedBoxWeights = expectedFullBoxesForSelection > 0
                ? allBoxWeights.Skip(priorFullBoxOffset).Take(expectedFullBoxesForSelection).ToList()
                : new List<LiveBucketBoxWeight>();

            var packaging = LiveBucketMetrics.CalculatePackaging(
                p3Count,
                processLimits?.PackProductsPerBoxTarget,
                processLimits?.PackAverageWeightMinG,
                selectedBoxWeights,
                product?.ValuePerUnit,
                product?.NominalUnitWeightG_P3);
            var packagedProductEquivalent = packaging.PackagedProductEquivalent ?? 0;
            var bucketMinutesDecimal = (decimal)(bEnd - bStart).TotalMinutes;
            var piecesPerHour = LiveBucketMetrics.CalculatePiecesPerHour(p1Count, p2Count, visCount, p3Count, packagedProductEquivalent, bucketMinutesDecimal, targetPiecesPerHour);
            var productionCounts = new LiveBucketProductionCounts(bStart, bEnd, run.ProductId, runId, p1Count, p2Count, visCount, p3Count, manualSortLossCount, manualSortLossPct);
            var processContext = await BuildProcessContext(runId, bStart, bEnd, ct);

            var p1Json = JsonSerializer.Serialize(new
            {
                bucketStartUtc = bStart,
                bucketEndUtc = bEnd,
                positions,
                perPos = p1PerPos,
                pieceStart = p1StartPiece,
                pieceEnd = p1EndPiece,
                pieceCount = p1Count
            }, _json);

            var p2Json = JsonSerializer.Serialize(new
            {
                positions,
                perPos = p2PerPos,
                pieceCount = p2Count,
                p2FirstUtc,
                p2LastUtc
            }, _json);

            var visJson = JsonSerializer.Serialize(new
            {
                pieceStart = p1StartPiece,
                pieceEnd = p1EndPiece,
                visFirstUtc,
                visLastUtc,
                visCount,
                totalDefects,
                defectRatePct = visCount > 0 ? Math.Round(totalDefects / (decimal)visCount * 100m, 2) : (decimal?)null,
                pareto
            }, _json);

            var p3Json = JsonSerializer.Serialize(new
            {
                // P3 window is derived from VIS/manual-sorting flow for this P1 bucket.
                p3WindowStartUtc = p3StartUtc,
                p3WindowEndUtc = p3EndUtc,
                positions,
                seed = p3Seed,
                perPos = p3PerPos,
                sourceCount = p3Count,
                p3Count,
                p3ProductsBeforeCohort,
                priorFullBoxOffset,
                productionCounts,
                piecesPerHour,
                packaging,
                processContext
            }, _json);

            // Mark final only when the downstream window for this P1 bucket should have fully materialized.
            // For active runs, finalized historical buckets are no longer recomputed on every worker cycle.
            // If VIS has not arrived, use the product VIS->P3 delay to avoid finalizing only on P1 bucket end.
            var downstreamMaterializationUtc = p3EndUtc ?? bEnd.AddMinutes(visToP3Minutes);
            var finalizationSafetyCutoffUtc = now.AddSeconds(-120);
            var isFinal = downstreamMaterializationUtc <= finalizationSafetyCutoffUtc;

            if (existing is null)
            {
                existing = new AnalyticsBucket20
                {
                    RunId = runId,
                    BucketStartUtc = bStart,
                    BucketEndUtc = bEnd,
                    Positions = positions,
                    P1StartPieceSeq = p1StartPiece,
                    P1EndPieceSeq = p1EndPiece,
                    P1PieceCount = p1Count,
                    P2PieceCount = p2Count,
                    IsFinal = isFinal,
                    P1Json = p1Json,
                    P2Json = p2Json,
                    VisParetoJson = visJson,
                    P3Json = p3Json,
                    CreatedBy = "system",
                    Source = "analytics"
                };
                _db.AnalyticsBuckets20.Add(existing);
            }
            else
            {
                existing.BucketEndUtc = bEnd;
                existing.Positions = positions;
                existing.P1StartPieceSeq = p1StartPiece;
                existing.P1EndPieceSeq = p1EndPiece;
                existing.P1PieceCount = p1Count;
                existing.P2PieceCount = p2Count;
                existing.IsFinal = isFinal;
                existing.P1Json = p1Json;
                existing.P2Json = p2Json;
                existing.VisParetoJson = visJson;
                existing.P3Json = p3Json;
                existing.UpdatedAtUtc = DateTime.UtcNow;
                existing.UpdatedBy = "system";
                existing.Source = "analytics";
            }

            await _db.SaveChangesAsync(ct);
        }

        // Return all persisted buckets for this run (ordered).
        return await _db.AnalyticsBuckets20.AsNoTracking()
            .Where(x => x.RunId == runId)
            .OrderByDescending(x => x.BucketStartUtc)
            .ToListAsync(ct);
    }

    public async Task<LiveBucket20Report> GetLastBuckets20(Guid runId, int maxBuckets = 12, CancellationToken ct = default)
    {
        maxBuckets = Math.Clamp(maxBuckets, 1, 200);
        var buckets = await _db.AnalyticsBuckets20.AsNoTracking()
            .Where(x => x.RunId == runId)
            .OrderByDescending(x => x.BucketStartUtc)
            .Take(maxBuckets)
            .ToListAsync(ct);

        return await BuildReport(runId, buckets.OrderByDescending(x => x.BucketStartUtc).ToList(), 20, ct);
    }

    public async Task<LiveBucket20Report> GetAllBuckets20(Guid runId, CancellationToken ct = default)
    {
        var buckets = await _db.AnalyticsBuckets20.AsNoTracking()
            .Where(x => x.RunId == runId)
            .OrderBy(x => x.BucketStartUtc)
            .ToListAsync(ct);

        return await BuildReport(runId, buckets, 20, ct);
    }

    private async Task<LiveBucket20Report> BuildReport(Guid runId, IReadOnlyList<AnalyticsBucket20> persistedBuckets, int bucketMinutes, CancellationToken ct = default)
    {
        var run = await _db.Runs.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, ct);
        var processLimits = run is null ? null : await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == run.ProductId, ct);
        var targetPiecesPerHour = processLimits?.ProductsPerHourTarget;

        var list = new List<LiveBucket20Dto>();
        foreach (var b in persistedBuckets)
        {
            var p1 = JsonSerializer.Deserialize<JsonElement>(b.P1Json, _json).Clone();
            var p2 = JsonSerializer.Deserialize<JsonElement>(b.P2Json, _json).Clone();
            var vis = JsonSerializer.Deserialize<JsonElement>(b.VisParetoJson, _json).Clone();
            var p3 = JsonSerializer.Deserialize<JsonElement>(b.P3Json, _json).Clone();

            var visCount = TryGetInt(vis, "visCount") ?? 0;
            var p3Count = TryGetInt(p3, "p3Count") ?? TryGetInt(p3, "sourceCount") ?? 0;
            var manualSortLossCount = visCount - p3Count;
            var manualSortLossPct = visCount > 0 ? Math.Round(manualSortLossCount / (decimal)visCount * 100m, 2) : (decimal?)null;
            var productionCounts = TryDeserialize<LiveBucketProductionCounts>(p3, "productionCounts")
                ?? new LiveBucketProductionCounts(b.BucketStartUtc, b.BucketEndUtc, run?.ProductId ?? Guid.Empty, runId, b.P1PieceCount, b.P2PieceCount, visCount, p3Count, manualSortLossCount, manualSortLossPct);
            var packaging = TryDeserialize<LiveBucketPackagingMetrics>(p3, "packaging")
                ?? LiveBucketMetrics.CalculatePackaging(p3Count, processLimits?.PackProductsPerBoxTarget, processLimits?.PackAverageWeightMinG, Array.Empty<LiveBucketBoxWeight>(), null, null);
            var piecesPerHour = TryDeserialize<LiveBucketPiecesPerHour>(p3, "piecesPerHour")
                ?? LiveBucketMetrics.CalculatePiecesPerHour(b.P1PieceCount, b.P2PieceCount, visCount, p3Count, packaging.PackagedProductEquivalent ?? 0, bucketMinutes, targetPiecesPerHour);
            var processContext = TryDeserialize<LiveBucketProcessContext>(p3, "processContext")
                ?? new LiveBucketProcessContext(null, null, null, null, null, null, null, null, null, null, null, null);

            list.Add(new LiveBucket20Dto(
                b.Id,
                b.RunId,
                run?.ProductId ?? productionCounts.ProductId,
                b.BucketStartUtc,
                b.BucketEndUtc,
                b.Positions,
                b.P1StartPieceSeq,
                b.P1EndPieceSeq,
                b.P1PieceCount,
                b.P2PieceCount,
                b.IsFinal,
                p1,
                p2,
                vis,
                p3,
                productionCounts,
                piecesPerHour,
                packaging,
                processContext));
        }

        var summary = LiveBucketMetrics.BuildSummary(list, bucketMinutes, targetPiecesPerHour);
        return new LiveBucket20Report(list, summary);
    }

    private static int? TryGetInt(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var prop)) return null;
        return prop.ValueKind switch
        {
            JsonValueKind.Number when prop.TryGetInt32(out var i) => i,
            _ => null
        };
    }

    private T? TryDeserialize<T>(JsonElement element, string propertyName) where T : class
    {
        try
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var prop)) return null;
            return JsonSerializer.Deserialize<T>(prop.GetRawText(), _json);
        }
        catch { return null; }
    }
}

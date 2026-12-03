using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("live")]
[Authorize(Policy = "OperatorOrAdmin")]
public class LiveController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IVisImageCache _img;
    private readonly OeeService _oee;
    private readonly ShiftResolverService _shiftResolver;
    private readonly ILogger<LiveController> _logger;
    private readonly ILiveRealtimeService _live;

    public LiveController(AppDbContext db, IVisImageCache img, OeeService oee, ShiftResolverService shiftResolver, ILogger<LiveController> logger, ILiveRealtimeService live)
    {
        _db = db;
        _img = img;
        _oee = oee;
        _shiftResolver = shiftResolver;
        _logger = logger;
        _live = live;
    }


    [HttpGet("realtime/snapshot")]
    public async Task<IActionResult> RealtimeSnapshot(CancellationToken ct)
    {
        var snapshot = await _live.GetSnapshotAsync(ct);
        return Ok(snapshot);
    }

    [HttpGet("realtime/replay")]
    public async Task<IActionResult> RealtimeReplay([FromQuery] string? afterEventId = null, [FromQuery] int count = 100, CancellationToken ct = default)
    {
        var events = await _live.ReadReplayAsync(afterEventId, count, ct);
        return Ok(new { events, count = events.Count, afterEventId });
    }

    [HttpGet("realtime/stream")]
    public async Task RealtimeStream([FromQuery] string? lastEventId = null, CancellationToken ct = default)
    {
        Response.Headers.Append("Content-Type", "text/event-stream");
        Response.Headers.Append("Cache-Control", "no-cache");
        Response.Headers.Append("X-Accel-Buffering", "no");

        var traceId = HttpContext.TraceIdentifier;
        _logger.LogInformation("Live realtime SSE stream connected. LastEventId={LastEventId} TraceId={TraceId}", lastEventId, traceId);

        try
        {
            var cursor = lastEventId;
            if (!string.IsNullOrWhiteSpace(lastEventId))
            {
                var replay = await _live.ReadReplayAsync(lastEventId, 500, ct);
                foreach (var e in replay)
                {
                    await WriteSse("snapshot", e.Snapshot, ct);
                    cursor = e.EventId;
                }
            }

            var snapshot = await _live.GetSnapshotAsync(ct);
            await WriteSse("snapshot", snapshot, ct);
            cursor = snapshot.LastEventId ?? cursor;

            while (!ct.IsCancellationRequested)
            {
                var events = await _live.ReadReplayAsync(cursor, 100, ct);
                if (events.Count == 0)
                {
                    await Response.WriteAsync($": heartbeat {DateTime.UtcNow:O}\n\n", ct);
                    await Response.Body.FlushAsync(ct);
                    await Task.Delay(1000, ct);
                    continue;
                }

                foreach (var e in events)
                {
                    await WriteSse("snapshot", e.Snapshot, ct);
                    cursor = e.EventId;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _logger.LogDebug("Live realtime SSE stream disconnected by client. TraceId={TraceId}", traceId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Live realtime SSE stream failed. TraceId={TraceId}", traceId);
            if (!ct.IsCancellationRequested)
            {
                try
                {
                    await WriteSse("error", new { message = "Live realtime stream failed. Legacy REST polling fallback remains available.", traceId }, ct);
                }
                catch (Exception writeEx) when (writeEx is IOException or InvalidOperationException or OperationCanceledException)
                {
                    _logger.LogDebug(writeEx, "Could not write live realtime SSE error event. TraceId={TraceId}", traceId);
                }
            }
        }
        finally
        {
            _logger.LogInformation("Live realtime SSE stream closed. TraceId={TraceId}", traceId);
        }
    }


    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] string? lineId = null, CancellationToken ct = default)
    {
        try
        {
            var runsQuery = _db.Runs.AsNoTracking()
                .Include(x => x.Product)
                .Where(x => x.Status == RunStatus.Running || x.Status == RunStatus.Draining);

            if (!string.IsNullOrWhiteSpace(lineId))
            {
                var requestedLineId = lineId.Trim();
                runsQuery = runsQuery.Where(x => x.LineId == requestedLineId);
            }

            var run = await runsQuery
                .OrderBy(x => x.Status == RunStatus.Running ? 0 : 1)
                .ThenByDescending(x => x.StartUtc)
                .FirstOrDefaultAsync(ct);

            var nowUtc = DateTime.UtcNow;
            if (run is null)
            {
                var openAlertsRaw = await _db.Alerts.AsNoTracking()
                    .Where(a => a.Status != AlertStatus.Closed)
                    .GroupBy(a => a.Severity)
                    .Select(g => new { severity = g.Key, count = g.Count() })
                    .ToListAsync(ct);
                var openAlerts = openAlertsRaw.Select(g => new { severity = g.severity.ToString(), g.count }).ToList();
                return Ok(new { running = false, generatedAtUtc = nowUtc, activeAlertsBySeverity = openAlerts });
            }

            var currentShift = await _shiftResolver.ResolveCurrentShiftAsync(nowUtc, ct);
            var shiftStartUtc = currentShift.ShiftStartUtc;
            var shiftEndUtc = currentShift.ShiftEndUtc;

            var vis = await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && x.TsUtc >= shiftStartUtc && x.TsUtc <= nowUtc)
                .GroupBy(_ => 1)
                .Select(g => new { Total = g.Count(), Defects = g.Sum(x => x.IsDefect ? 1 : 0) })
                .FirstOrDefaultAsync();

            var topDefect = await _db.VisualDefectEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id && x.IsDefect && x.TsUtc >= shiftStartUtc && x.TsUtc <= nowUtc)
                .GroupBy(x => x.DefectType ?? "OTHER")
                .Select(g => new { code = g.Key, count = g.Count() })
                .OrderByDescending(x => x.count)
                .FirstOrDefaultAsync();

            var activeAlertsRaw = await _db.Alerts.AsNoTracking()
                .Where(a => a.RunId == run.Id && a.Status != AlertStatus.Closed)
                .Where(a => a.Status != AlertStatus.Snoozed || (a.SnoozedUntilUtc != null && a.SnoozedUntilUtc <= nowUtc))
                .GroupBy(a => a.Severity)
                .Select(g => new { severity = g.Key, count = g.Count() })
                .ToListAsync();
            var activeAlerts = activeAlertsRaw.Select(g => new { severity = g.severity.ToString(), g.count }).ToList();

            var lastTelemetry = await _db.LineTelemetryEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id)
                .OrderByDescending(x => x.TsUtc)
                .Select(x => new { x.TsUtc, x.LineSpeedMps, x.ProductsPerHour, x.ProoferTemperatureC, x.OvenZone1TemperatureC, x.OvenZone2TemperatureC, x.OvenZone3TemperatureC, x.OvenZone4TemperatureC, x.AmbientTemperatureC, x.AmbientHumidityPct, x.SourceDeviceId })
                .FirstOrDefaultAsync();

            var last20Weights = await _db.PackagingWeightEvents.AsNoTracking()
                .Where(x => x.RunId == run.Id)
                .OrderByDescending(x => x.TsUtc)
                .Take(20)
                .Select(x => x.WeightG)
                .ToListAsync();

            decimal giveawayKg = 0m;
            decimal shiftOee = 0m;
            try
            {
                var oee = await _oee.ComputeWindow(run.Id, Max(run.StartUtc, shiftStartUtc), nowUtc, nowUtc);
                shiftOee = oee.TotalOee;
                giveawayKg = oee.Extras.GiveawayKg;
            }
            catch
            {
                // The management dashboard must stay available even if the heavier OEE window has incomplete data.
            }

            return Ok(new
            {
                running = true,
                generatedAtUtc = nowUtc,
                currentShift = new { shiftCode = currentShift.ShiftCode, shiftName = currentShift.ShiftName, shiftStartUtc, shiftEndUtc, fromConfiguredCalendar = currentShift.FromConfiguredCalendar },
                run = new { runId = run.Id, lineId = run.LineId, status = run.Status.ToString(), run.StartUtc, run.ProductionEndUtc, product = new { run.ProductId, run.Product!.Code, run.Product.Name } },
                shiftOee,
                activeAlertsBySeverity = activeAlerts,
                topDefect,
                defectRate = vis is not null && vis.Total > 0 ? Math.Round((decimal)vis.Defects / vis.Total, 4) : 0m,
                defectTotal = vis?.Defects ?? 0,
                visTotal = vis?.Total ?? 0,
                giveawayKg,
                packaging = new { avgWeightLast20G = last20Weights.Count > 0 ? Math.Round(last20Weights.Average(), 1) : (decimal?)null, weightSampleCount = last20Weights.Count },
                lastTelemetry,
                lineStatus = run.Status.ToString()
            });
        }
        catch (Exception ex)
        {
            // Return a real JSON error instead of letting the browser show ERR_EMPTY_RESPONSE.
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                error = "live_summary_failed",
                detail = ex.Message,
                exceptionType = ex.GetType().Name,
                traceId = HttpContext.TraceIdentifier
            });
        }
    }


    [HttpGet("current-run")]
    public async Task<IActionResult> CurrentRun()
    {
        // Prefer RUNNING; fallback to DRAINING (end production but still counting downstream)
        var run = await _db.Runs
            .AsNoTracking()
            .Include(x => x.Product)
            .Where(x => x.Status == RunStatus.Running || x.Status == RunStatus.Draining)
            .OrderBy(x => x.Status == RunStatus.Running ? 0 : 1)
            .ThenByDescending(x => x.StartUtc)
            .FirstOrDefaultAsync();

        if (run is null) return Ok(new { running = false });

        var batches = await _db.Batches
            .AsNoTracking()
            .Where(x => x.RunId == run.Id)
            .OrderBy(x => x.BatchNumber)
            .Select(x => new
            {
                x.Id,
                x.BatchNumber,
                x.Status,
                x.Disposition,
                x.MixedAtUtc,
                x.AddedToLineAtUtc,
                x.ProofingActualMinutes
            })
            .ToListAsync();

        return Ok(new
        {
            running = true,
            run = new
            {
                runId = run.Id,
                run.StartUtc,
                run.Status,
                run.ProductionEndUtc,
                product = new { run.ProductId, run.Product!.Code, run.Product.Name },
                batches
            }
        });
    }

    [HttpGet("points/{point}")]
    public async Task<IActionResult> PointSnapshot(string point)
    {
        if (!Enum.TryParse<PointCode>(point, true, out var p))
            return BadRequest(new { error = "Invalid point" });

        var run = await _db.Runs.AsNoTracking()
            .Where(x => x.Status == RunStatus.Running || x.Status == RunStatus.Draining)
            .OrderBy(x => x.Status == RunStatus.Running ? 0 : 1)
            .ThenByDescending(x => x.StartUtc)
            .FirstOrDefaultAsync();
        if (run is null) return Ok(new { running = false, point = p.ToString() });

        var since = DateTime.UtcNow.AddMinutes(-2);

        if (p is PointCode.P1 or PointCode.P2)
        {
            var lastRowIndex = await _db.MeasurementEvents
                .AsNoTracking()
                .Where(x => x.RunId == run.Id && x.Point == p && x.RowIndex != null && x.TsUtc >= since)
                .OrderByDescending(x => x.RowIndex)
                .Select(x => x.RowIndex)
                .FirstOrDefaultAsync();

            var lastRow = await _db.MeasurementEvents
                .AsNoTracking()
                .Where(x => x.RunId == run.Id && x.Point == p && x.RowIndex == lastRowIndex && x.TsUtc >= since)
                .OrderBy(x => x.PosInRow)
                .Take(14)
                .Select(x => new
                {
                    x.PieceUid,
                    x.RowIndex,
                    x.PosInRow,
                    x.WidthMm,
                    x.LengthMm,
                    x.HeightMm,
                    x.VolumeMm3,
                    x.EstimatedWeightG,
                    x.DoughTemperatureC,
                    x.WeightConfidence,
                    x.CohortId,
                    x.TsUtc
                })
                .ToListAsync();

            return Ok(new { running = true, runId = run.Id, point = p.ToString(), pieces = lastRow });
        }
        else
        {
            var lastPieces = await _db.MeasurementEvents
                .AsNoTracking()
                .Where(x => x.RunId == run.Id && x.Point == p && x.TsUtc >= since)
                .OrderByDescending(x => x.TsUtc)
                .Take(25)
                .Select(x => new
                {
                    x.PieceUid,
                    x.WidthMm,
                    x.LengthMm,
                    x.HeightMm,
                    x.VolumeMm3,
                    x.EstimatedWeightG,
                    x.DoughTemperatureC,
                    x.WeightConfidence,
                    x.TsUtc
                })
                .ToListAsync();

            return Ok(new { running = true, runId = run.Id, point = p.ToString(), pieces = lastPieces });
        }
    }

    [HttpGet("vis/defects")]
    public async Task<IActionResult> VisDefects([FromQuery] int limit = 16)
    {
        limit = Math.Clamp(limit, 1, 16);
        var run = await _db.Runs.AsNoTracking()
            .Where(x => x.Status == RunStatus.Running || x.Status == RunStatus.Draining)
            .OrderBy(x => x.Status == RunStatus.Running ? 0 : 1)
            .ThenByDescending(x => x.StartUtc)
            .FirstOrDefaultAsync();
        if (run is null) return Ok(new { running = false, defects = Array.Empty<object>() });

        var since = DateTime.UtcNow.AddMinutes(-10);
        var defects = await _db.VisualDefectEvents
            .AsNoTracking()
            .Where(x => x.RunId == run.Id && x.IsDefect && x.TsUtc >= since)
            .OrderByDescending(x => x.TsUtc)
            .Take(limit)
            .Select(x => new
            {
                x.Id,
                x.TsUtc,
                x.DefectType,
                x.Confidence,
                x.ImageTokenId
            })
            .ToListAsync();

        return Ok(new { running = true, runId = run.Id, defects });
    }



    public record LineTelemetryRequest(
        DateTime? TsUtc,
        decimal? ProoferTemperatureC,
        decimal? ProoferTimeMinutes,
        decimal? LineSpeedMps,
        decimal? ProductsPerHour,
        decimal? OvenZone1TemperatureC,
        decimal? OvenZone2TemperatureC,
        decimal? OvenZone3TemperatureC,
        decimal? OvenZone4TemperatureC,
        decimal? CoolerTemperatureC,
        decimal? FreezerTemperatureC,
        decimal? AmbientTemperatureC,
        decimal? AmbientHumidityPct,
        string? SourceDeviceId
    );

    public record PackagingLoadRequest(DateTime? TsUtc, int ProductsInBox, int TargetProductsInBox, string? SourceDeviceId);
    public record PackagingWeightRequest(DateTime? TsUtc, decimal WeightG, string? SourceDeviceId);

    [HttpGet("telemetry")]
    public async Task<IActionResult> TelemetrySnapshot()
    {
        var run = await _db.Runs.AsNoTracking()
            .Include(x => x.Product)
            .Where(x => x.Status == RunStatus.Running || x.Status == RunStatus.Draining)
            .OrderBy(x => x.Status == RunStatus.Running ? 0 : 1)
            .ThenByDescending(x => x.StartUtc)
            .FirstOrDefaultAsync();

        if (run is null) return Ok(new { running = false });

        var telemetry = await _db.LineTelemetryEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id)
            .OrderByDescending(x => x.TsUtc)
            .Select(x => new
            {
                x.Id,
                x.TsUtc,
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
                x.AmbientHumidityPct,
                x.SourceDeviceId
            })
            .FirstOrDefaultAsync();

        var lastLoad = await _db.PackagingLoadEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id)
            .OrderByDescending(x => x.TsUtc)
            .Select(x => new { x.Id, x.TsUtc, x.ProductsInBox, x.TargetProductsInBox, x.SourceDeviceId })
            .FirstOrDefaultAsync();

        var last20Loads = await _db.PackagingLoadEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id)
            .OrderByDescending(x => x.TsUtc)
            .Take(20)
            .Select(x => x.ProductsInBox)
            .ToListAsync();

        var last20Weights = await _db.PackagingWeightEvents.AsNoTracking()
            .Where(x => x.RunId == run.Id)
            .OrderByDescending(x => x.TsUtc)
            .Take(20)
            .Select(x => x.WeightG)
            .ToListAsync();

        return Ok(new
        {
            running = true,
            runId = run.Id,
            product = new { run.ProductId, run.Product!.Code, run.Product.Name },
            telemetry,
            packaging = new
            {
                lastLoad,
                avgProductsLast20 = last20Loads.Count > 0 ? Math.Round(last20Loads.Average(x => (decimal)x), 2) : (decimal?)null,
                loadSampleCount = last20Loads.Count,
                avgWeightLast20G = last20Weights.Count > 0 ? Math.Round(last20Weights.Average(), 1) : (decimal?)null,
                weightSampleCount = last20Weights.Count
            }
        });
    }

    [HttpPost("telemetry")]
    public async Task<IActionResult> AddTelemetry([FromBody] LineTelemetryRequest req)
    {
        var run = await CurrentActiveRunAsync();
        if (run is null) return BadRequest(new { error = "No active run" });

        var tsUtc = LiveInputValidator.NormalizeTimestamp(req.TsUtc);
        var sourceDeviceId = LiveInputValidator.NormalizeSourceDeviceId(req.SourceDeviceId, "manual-live-cockpit");
        var validationErrors = LiveInputValidator.ValidateTimestamp(tsUtc, run).Errors
            .Concat(LiveInputValidator.ValidateTelemetry(req.ProoferTemperatureC, req.ProoferTimeMinutes, req.LineSpeedMps, req.ProductsPerHour, req.OvenZone1TemperatureC, req.OvenZone2TemperatureC, req.OvenZone3TemperatureC, req.OvenZone4TemperatureC, req.CoolerTemperatureC, req.FreezerTemperatureC, req.AmbientTemperatureC, req.AmbientHumidityPct, sourceDeviceId).Errors)
            .Distinct()
            .ToList();
        if (validationErrors.Count > 0) return BadRequest(new { error = "invalid_live_telemetry", quarantine = true, details = validationErrors });

        var processLimits = await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == run.ProductId);
        var outOfRangeEvidence = BuildTelemetryOutOfRangeEvidence(req, processLimits);

        var by = User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value ?? User.Identity?.Name;
        var telemetryEvent = new LineTelemetryEvent
        {
            RunId = run.Id,
            TsUtc = tsUtc,
            ProoferTemperatureC = req.ProoferTemperatureC,
            ProoferTimeMinutes = req.ProoferTimeMinutes,
            LineSpeedMps = req.LineSpeedMps,
            ProductsPerHour = req.ProductsPerHour,
            OvenZone1TemperatureC = req.OvenZone1TemperatureC,
            OvenZone2TemperatureC = req.OvenZone2TemperatureC,
            OvenZone3TemperatureC = req.OvenZone3TemperatureC,
            OvenZone4TemperatureC = req.OvenZone4TemperatureC,
            CoolerTemperatureC = req.CoolerTemperatureC,
            FreezerTemperatureC = req.FreezerTemperatureC,
            AmbientTemperatureC = req.AmbientTemperatureC,
            AmbientHumidityPct = req.AmbientHumidityPct,
            SourceDeviceId = sourceDeviceId,
            CreatedBy = by,
            Source = "ui"
        };
        _db.LineTelemetryEvents.Add(telemetryEvent);

        await _db.SaveChangesAsync();
        await _live.PublishTelemetryAsync(telemetryEvent, run.Product, HttpContext.RequestAborted);
        return Ok(new { accepted = true, quarantined = false, outOfRangeEvidence });
    }

    [HttpPost("packaging/load")]
    public async Task<IActionResult> AddPackagingLoad([FromBody] PackagingLoadRequest req)
    {
        var run = await CurrentActiveRunAsync();
        if (run is null) return BadRequest(new { error = "No active run" });

        var tsUtc = LiveInputValidator.NormalizeTimestamp(req.TsUtc);
        var sourceDeviceId = LiveInputValidator.NormalizeSourceDeviceId(req.SourceDeviceId, "manual-live-cockpit");
        var validation = LiveInputValidator.ValidatePackagingLoad(tsUtc, run, req.ProductsInBox, req.TargetProductsInBox, sourceDeviceId);
        if (!validation.IsValid) return BadRequest(new { error = "invalid_packaging_load", quarantine = true, details = validation.Errors });

        var processLimits = await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == run.ProductId);
        var outOfRangeEvidence = BuildPackagingLoadOutOfRangeEvidence(req.ProductsInBox, req.TargetProductsInBox, processLimits);

        var by = User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value ?? User.Identity?.Name;
        var loadEvent = new PackagingLoadEvent
        {
            RunId = run.Id,
            TsUtc = tsUtc,
            ProductsInBox = req.ProductsInBox,
            TargetProductsInBox = req.TargetProductsInBox,
            SourceDeviceId = sourceDeviceId,
            CreatedBy = by,
            Source = "ui"
        };
        _db.PackagingLoadEvents.Add(loadEvent);
        await _db.SaveChangesAsync();
        await _live.PublishPackagingLoadAsync(loadEvent, run.Product, HttpContext.RequestAborted);
        return Ok(new { accepted = true, quarantined = false, outOfRangeEvidence });
    }

    [HttpPost("packaging/weight")]
    public async Task<IActionResult> AddPackagingWeight([FromBody] PackagingWeightRequest req)
    {
        var run = await CurrentActiveRunAsync();
        if (run is null) return BadRequest(new { error = "No active run" });

        var tsUtc = LiveInputValidator.NormalizeTimestamp(req.TsUtc);
        var sourceDeviceId = LiveInputValidator.NormalizeSourceDeviceId(req.SourceDeviceId, "manual-live-cockpit");
        var validation = LiveInputValidator.ValidatePackagingWeight(tsUtc, run, req.WeightG, sourceDeviceId);
        if (!validation.IsValid) return BadRequest(new { error = "invalid_packaging_weight", quarantine = true, details = validation.Errors });

        var processLimits = await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == run.ProductId);
        var outOfRangeEvidence = BuildPackagingWeightOutOfRangeEvidence(req.WeightG, processLimits);

        var by = User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value ?? User.Identity?.Name;
        var weightEvent = new PackagingWeightEvent
        {
            RunId = run.Id,
            TsUtc = tsUtc,
            WeightG = req.WeightG,
            SourceDeviceId = sourceDeviceId,
            CreatedBy = by,
            Source = "ui"
        };
        _db.PackagingWeightEvents.Add(weightEvent);
        await _db.SaveChangesAsync();
        await _live.PublishPackagingWeightAsync(weightEvent, run.Product, HttpContext.RequestAborted);
        return Ok(new { accepted = true, quarantined = false, outOfRangeEvidence });
    }


    private static IReadOnlyList<string> BuildTelemetryOutOfRangeEvidence(LineTelemetryRequest req, ProductProcessLimits? limits)
    {
        var evidence = new List<string>();
        if (limits is null) return evidence;
        AddRangeEvidence(evidence, "Proofer temperature", req.ProoferTemperatureC, limits.ProoferTemperatureMinC, limits.ProoferTemperatureMaxC);
        AddRangeEvidence(evidence, "Proofer time", req.ProoferTimeMinutes, limits.ProoferTimeMinMinutes, limits.ProoferTimeMaxMinutes);
        AddRangeEvidence(evidence, "Line speed", req.LineSpeedMps, limits.LineSpeedMinMps, limits.LineSpeedMaxMps);
        AddRangeEvidence(evidence, "Products per hour", req.ProductsPerHour, limits.ProductsPerHourMin, limits.ProductsPerHourMax);
        AddRangeEvidence(evidence, "Oven zone 1 temperature", req.OvenZone1TemperatureC, limits.OvenZone1TemperatureMinC, limits.OvenZone1TemperatureMaxC);
        AddRangeEvidence(evidence, "Oven zone 2 temperature", req.OvenZone2TemperatureC, limits.OvenZone2TemperatureMinC, limits.OvenZone2TemperatureMaxC);
        AddRangeEvidence(evidence, "Oven zone 3 temperature", req.OvenZone3TemperatureC, limits.OvenZone3TemperatureMinC, limits.OvenZone3TemperatureMaxC);
        AddRangeEvidence(evidence, "Oven zone 4 temperature", req.OvenZone4TemperatureC, limits.OvenZone4TemperatureMinC, limits.OvenZone4TemperatureMaxC);
        AddRangeEvidence(evidence, "Cooler temperature", req.CoolerTemperatureC, limits.CoolerTemperatureMinC, limits.CoolerTemperatureMaxC);
        AddRangeEvidence(evidence, "Freezer temperature", req.FreezerTemperatureC, limits.FreezerTemperatureMinC, limits.FreezerTemperatureMaxC);
        return evidence;
    }


    private static IReadOnlyList<string> BuildPackagingLoadOutOfRangeEvidence(int productsInBox, int targetProductsInBox, ProductProcessLimits? limits)
    {
        var evidence = new List<string>();
        if (limits is null) return evidence;
        AddRangeEvidence(evidence, "Products in box", productsInBox, limits.PackProductsPerBoxMin, limits.PackProductsPerBoxMax);
        AddRangeEvidence(evidence, "Target products in box", targetProductsInBox, limits.PackProductsPerBoxMin, limits.PackProductsPerBoxMax);
        return evidence;
    }

    private static IReadOnlyList<string> BuildPackagingWeightOutOfRangeEvidence(decimal weightG, ProductProcessLimits? limits)
    {
        var evidence = new List<string>();
        if (limits is not null) AddRangeEvidence(evidence, "Box weight", weightG, limits.PackAverageWeightMinG, limits.PackAverageWeightMaxG);
        return evidence;
    }

    private static void AddRangeEvidence(List<string> evidence, string label, decimal? value, decimal? min, decimal? max)
    {
        if (!value.HasValue) return;
        if (min.HasValue && value.Value < min.Value) evidence.Add($"{label} is below process limit ({value.Value} < {min.Value}).");
        if (max.HasValue && value.Value > max.Value) evidence.Add($"{label} is above process limit ({value.Value} > {max.Value}).");
    }

    private async Task<Run?> CurrentActiveRunAsync()
    {
        return await _db.Runs
            .Where(x => x.Status == RunStatus.Running || x.Status == RunStatus.Draining)
            .OrderBy(x => x.Status == RunStatus.Running ? 0 : 1)
            .ThenByDescending(x => x.StartUtc)
            .FirstOrDefaultAsync();
    }


    [HttpGet("images/{token}")]
    [Authorize(Policy = "OperatorOrAdmin")] // token is short-lived TTL, no history
    public async Task<IActionResult> GetImage(string token)
    {
        var bytes = await _img.GetAsync(token);
        if (bytes is null) return NotFound();
        return File(bytes, "image/png", enableRangeProcessing: false);
    }

    // Lightweight realtime for VIS + prompts (SSE). Keeps frontend simple.
    [HttpGet("stream")]
    public async Task Stream(CancellationToken ct)
    {
        Response.Headers.Append("Content-Type", "text/event-stream");
        Response.Headers.Append("Cache-Control", "no-cache");
        Response.Headers.Append("X-Accel-Buffering", "no");

        var traceId = HttpContext.TraceIdentifier;
        _logger.LogInformation("Legacy live SSE stream connected. TraceId={TraceId}", traceId);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var run = await _db.Runs.AsNoTracking()
                    .Where(x => x.Status == RunStatus.Running || x.Status == RunStatus.Draining)
                    .OrderBy(x => x.Status == RunStatus.Running ? 0 : 1)
                    .ThenByDescending(x => x.StartUtc)
                    .FirstOrDefaultAsync(ct);
                if (run is null)
                {
                    await WriteSse("run", new { running = false }, ct);
                    await Task.Delay(1000, ct);
                    continue;
                }

                var since = DateTime.UtcNow.AddMinutes(-10);

                // VIS: camera counts ALL pieces (OK + defects). UI shows images only for defects (live token TTL).
                var visCounts = await _db.VisualDefectEvents.AsNoTracking()
                    .Where(x => x.RunId == run.Id && x.TsUtc >= since)
                    .GroupBy(_ => 1)
                    .Select(g => new { Total = g.Count(), Defects = g.Sum(x => x.IsDefect ? 1 : 0) })
                    .FirstOrDefaultAsync(ct);

                var visTotal = visCounts?.Total ?? 0;
                var visDefects = visCounts?.Defects ?? 0;
                var visGood = Math.Max(0, visTotal - visDefects);
                var visDefectRate = visTotal > 0 ? Math.Round((decimal)visDefects / visTotal, 4) : 0m;

                var defects = await _db.VisualDefectEvents.AsNoTracking()
                    .Where(x => x.RunId == run.Id && x.IsDefect && x.TsUtc >= since)
                    .OrderByDescending(x => x.TsUtc)
                    .Take(16)
                    .Select(x => new { x.Id, x.TsUtc, x.DefectType, x.Confidence, x.ImageTokenId })
                    .ToListAsync(ct);

                var prompts = await _db.OperatorPrompts.AsNoTracking()
                    .Where(x => x.RunId == run.Id && x.Status == PromptStatus.Open)
                    .OrderByDescending(x => x.TriggeredAtUtc)
                    .Take(5)
                    .Select(x => new { x.Id, x.Type, x.TriggeredAtUtc, x.ThresholdSec, x.PayloadJson })
                    .ToListAsync(ct);

                var nowUtc = DateTime.UtcNow;
                var rawAlerts = await _db.Alerts.AsNoTracking()
                    .Where(a => a.RunId == run.Id && a.Status != AlertStatus.Closed)
                    .Where(a => a.Status != AlertStatus.Snoozed || (a.SnoozedUntilUtc != null && a.SnoozedUntilUtc <= nowUtc))
                    .OrderByDescending(a => a.Severity)
                    .ThenByDescending(a => a.TriggeredAtUtc)
                    .Take(5)
                    .Select(a => new { a.Id, a.Type, a.Title, a.Message, a.Severity, a.Status, a.TriggeredAtUtc, a.SnoozedUntilUtc })
                    .ToListAsync(ct);

                var alerts = rawAlerts.Select(a => new { a.Id, a.Type, a.Title, a.Message, severity = a.Severity.ToString(), status = a.Status.ToString(), a.TriggeredAtUtc, a.SnoozedUntilUtc }).ToList();

                await WriteSse("snapshot", new { running = true, runId = run.Id, status = run.Status.ToString(), productionEndUtc = run.ProductionEndUtc, vis = new { total = visTotal, defects = visDefects, good = visGood, defectRate = visDefectRate }, defects, prompts, alerts }, ct);
                await Task.Delay(1000, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _logger.LogDebug("Legacy live SSE stream disconnected by client. TraceId={TraceId}", traceId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Legacy live SSE stream failed. TraceId={TraceId}", traceId);
            if (!ct.IsCancellationRequested)
            {
                try
                {
                    await WriteSse("error", new { message = "Legacy live stream failed. REST polling fallback remains available.", traceId }, ct);
                }
                catch (Exception writeEx) when (writeEx is IOException or InvalidOperationException or OperationCanceledException)
                {
                    _logger.LogDebug(writeEx, "Could not write live SSE error event. TraceId={TraceId}", traceId);
                }
            }
        }
        finally
        {
            _logger.LogInformation("Legacy live SSE stream closed. TraceId={TraceId}", traceId);
        }
    }

    
    private static readonly JsonSerializerOptions _sseJson = new(JsonSerializerDefaults.Web);

private static DateTime Max(DateTime a, DateTime b) => a >= b ? a : b;

private async Task WriteSse(string evt, object data, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(data, _sseJson);
        await Response.WriteAsync($"event: {evt}\n", ct);
        await Response.WriteAsync($"data: {json}\n\n", ct);
        await Response.Body.FlushAsync(ct);
    }
}

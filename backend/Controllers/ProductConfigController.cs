using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("products/{productId:guid}")]
[Authorize(Policy = "AdminOnly")]
public class ProductConfigController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public ProductConfigController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public record DensityDefaultsDto(decimal DensityP1, decimal DensityP2, decimal DensityP3);

    [HttpPut("density-defaults")]
    public async Task<IActionResult> UpsertDensities(Guid productId, [FromBody] DensityDefaultsDto dto)
    {
        var product = await _db.Products.FirstOrDefaultAsync(x => x.Id == productId);
        if (product is null) return NotFound();

        var candidate = new ProductDensityDefaults
        {
            ProductId = productId,
            DensityP1_GPerCm3 = dto.DensityP1,
            DensityP2_GPerCm3 = dto.DensityP2,
            DensityP3_GPerCm3 = dto.DensityP3
        };
        var validation = ProductMasterdataValidator.ValidateDensityDefaults(candidate);
        if (!validation.IsValid) return BadRequest(new { error = "invalid_density_defaults", details = validation.Errors });

        var by = ActorEmail();
        var existing = await _db.ProductDensityDefaults.FirstOrDefaultAsync(x => x.ProductId == productId);
        if (existing is null)
        {
            candidate.CreatedBy = by;
            candidate.Source = "ui";
            _db.ProductDensityDefaults.Add(candidate);
        }
        else
        {
            existing.DensityP1_GPerCm3 = dto.DensityP1;
            existing.DensityP2_GPerCm3 = dto.DensityP2;
            existing.DensityP3_GPerCm3 = dto.DensityP3;
            existing.UpdatedAtUtc = DateTime.UtcNow;
            existing.UpdatedBy = by;
            existing.Source = "ui";
            existing.DataStamp = Guid.NewGuid().ToString("N");
        }

        await _db.SaveChangesAsync();
        await WriteMasterdataAuditAsync("DENSITY_DEFAULTS_UPSERT", productId, dto);
        return Ok();
    }

    public record ProcessLimitsDto(
        decimal? ProoferTemperatureTargetC, decimal? ProoferTemperatureMinC, decimal? ProoferTemperatureMaxC,
        decimal? ProoferTimeTargetMinutes, decimal? ProoferTimeMinMinutes, decimal? ProoferTimeMaxMinutes,
        decimal? LineSpeedTargetMps, decimal? LineSpeedMinMps, decimal? LineSpeedMaxMps,
        decimal? ProductsPerHourTarget, decimal? ProductsPerHourMin, decimal? ProductsPerHourMax,
        decimal? OvenZone1TemperatureTargetC, decimal? OvenZone1TemperatureMinC, decimal? OvenZone1TemperatureMaxC,
        decimal? OvenZone2TemperatureTargetC, decimal? OvenZone2TemperatureMinC, decimal? OvenZone2TemperatureMaxC,
        decimal? OvenZone3TemperatureTargetC, decimal? OvenZone3TemperatureMinC, decimal? OvenZone3TemperatureMaxC,
        decimal? OvenZone4TemperatureTargetC, decimal? OvenZone4TemperatureMinC, decimal? OvenZone4TemperatureMaxC,
        decimal? CoolerTemperatureTargetC, decimal? CoolerTemperatureMinC, decimal? CoolerTemperatureMaxC,
        decimal? FreezerTemperatureTargetC, decimal? FreezerTemperatureMinC, decimal? FreezerTemperatureMaxC,
        decimal? PackProductsPerBoxTarget, decimal? PackProductsPerBoxMin, decimal? PackProductsPerBoxMax,
        decimal? PackAverageWeightTargetG, decimal? PackAverageWeightMinG, decimal? PackAverageWeightMaxG,
        decimal? VisToP3DistanceMeters,
        int? VisTtlOverrideSeconds
    );

    [HttpGet("process-limits")]
    public async Task<IActionResult> GetProcessLimits(Guid productId)
    {
        var product = await _db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId);
        if (product is null) return NotFound();

        var limits = await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == productId);
        if (limits is null) return Ok(new { exists = false, limits = DefaultProcessLimits() });

        return Ok(new { exists = true, limits = ToDto(limits) });
    }

    [HttpPut("process-limits")]
    public async Task<IActionResult> UpsertProcessLimits(Guid productId, [FromBody] ProcessLimitsDto dto)
    {
        var product = await _db.Products.FirstOrDefaultAsync(x => x.Id == productId);
        if (product is null) return NotFound();

        var candidate = new ProductProcessLimits { ProductId = productId };
        ApplyDto(candidate, dto);
        var validation = ProductMasterdataValidator.ValidateProcessLimits(candidate, requireComplete: true);
        if (!validation.IsValid) return BadRequest(new { error = "invalid_process_limits", details = validation.Errors });

        var by = ActorEmail();
        var existing = await _db.ProductProcessLimits.FirstOrDefaultAsync(x => x.ProductId == productId);
        if (existing is null)
        {
            existing = new ProductProcessLimits
            {
                ProductId = productId,
                CreatedBy = by,
                Source = "ui"
            };
            _db.ProductProcessLimits.Add(existing);
        }
        else
        {
            existing.UpdatedAtUtc = DateTime.UtcNow;
            existing.UpdatedBy = by;
            existing.Source = "ui";
            existing.DataStamp = Guid.NewGuid().ToString("N");
        }

        ApplyDto(existing, dto);
        await _db.SaveChangesAsync();
        await WriteMasterdataAuditAsync("PROCESS_LIMITS_UPSERT", productId, dto);
        return Ok();
    }

    private static ProcessLimitsDto DefaultProcessLimits() => new(
        37m, 35m, 39m,
        52m, 45m, 60m,
        0.82m, 0.70m, 0.95m,
        7000m, 6200m, 7800m,
        183m, 178m, 188m,
        196m, 190m, 202m,
        211m, 205m, 218m,
        205m, 198m, 212m,
        5m, 2m, 8m,
        -19m, -22m, -16m,
        24m, 23m, 25m,
        12000m, 11500m, 12500m,
        100m,
        null
    );

    private static ProcessLimitsDto ToDto(ProductProcessLimits x) => new(
        x.ProoferTemperatureTargetC, x.ProoferTemperatureMinC, x.ProoferTemperatureMaxC,
        x.ProoferTimeTargetMinutes, x.ProoferTimeMinMinutes, x.ProoferTimeMaxMinutes,
        x.LineSpeedTargetMps, x.LineSpeedMinMps, x.LineSpeedMaxMps,
        x.ProductsPerHourTarget, x.ProductsPerHourMin, x.ProductsPerHourMax,
        x.OvenZone1TemperatureTargetC, x.OvenZone1TemperatureMinC, x.OvenZone1TemperatureMaxC,
        x.OvenZone2TemperatureTargetC, x.OvenZone2TemperatureMinC, x.OvenZone2TemperatureMaxC,
        x.OvenZone3TemperatureTargetC, x.OvenZone3TemperatureMinC, x.OvenZone3TemperatureMaxC,
        x.OvenZone4TemperatureTargetC, x.OvenZone4TemperatureMinC, x.OvenZone4TemperatureMaxC,
        x.CoolerTemperatureTargetC, x.CoolerTemperatureMinC, x.CoolerTemperatureMaxC,
        x.FreezerTemperatureTargetC, x.FreezerTemperatureMinC, x.FreezerTemperatureMaxC,
        x.PackProductsPerBoxTarget, x.PackProductsPerBoxMin, x.PackProductsPerBoxMax,
        x.PackAverageWeightTargetG, x.PackAverageWeightMinG, x.PackAverageWeightMaxG,
        x.VisToP3DistanceMeters,
        x.VisTtlOverrideSeconds
    );

    private static void ApplyDto(ProductProcessLimits x, ProcessLimitsDto dto)
    {
        x.ProoferTemperatureTargetC = dto.ProoferTemperatureTargetC;
        x.ProoferTemperatureMinC = dto.ProoferTemperatureMinC;
        x.ProoferTemperatureMaxC = dto.ProoferTemperatureMaxC;
        x.ProoferTimeTargetMinutes = dto.ProoferTimeTargetMinutes;
        x.ProoferTimeMinMinutes = dto.ProoferTimeMinMinutes;
        x.ProoferTimeMaxMinutes = dto.ProoferTimeMaxMinutes;
        x.LineSpeedTargetMps = dto.LineSpeedTargetMps;
        x.LineSpeedMinMps = dto.LineSpeedMinMps;
        x.LineSpeedMaxMps = dto.LineSpeedMaxMps;
        x.ProductsPerHourTarget = dto.ProductsPerHourTarget;
        x.ProductsPerHourMin = dto.ProductsPerHourMin;
        x.ProductsPerHourMax = dto.ProductsPerHourMax;
        x.OvenZone1TemperatureTargetC = dto.OvenZone1TemperatureTargetC;
        x.OvenZone1TemperatureMinC = dto.OvenZone1TemperatureMinC;
        x.OvenZone1TemperatureMaxC = dto.OvenZone1TemperatureMaxC;
        x.OvenZone2TemperatureTargetC = dto.OvenZone2TemperatureTargetC;
        x.OvenZone2TemperatureMinC = dto.OvenZone2TemperatureMinC;
        x.OvenZone2TemperatureMaxC = dto.OvenZone2TemperatureMaxC;
        x.OvenZone3TemperatureTargetC = dto.OvenZone3TemperatureTargetC;
        x.OvenZone3TemperatureMinC = dto.OvenZone3TemperatureMinC;
        x.OvenZone3TemperatureMaxC = dto.OvenZone3TemperatureMaxC;
        x.OvenZone4TemperatureTargetC = dto.OvenZone4TemperatureTargetC;
        x.OvenZone4TemperatureMinC = dto.OvenZone4TemperatureMinC;
        x.OvenZone4TemperatureMaxC = dto.OvenZone4TemperatureMaxC;
        x.CoolerTemperatureTargetC = dto.CoolerTemperatureTargetC;
        x.CoolerTemperatureMinC = dto.CoolerTemperatureMinC;
        x.CoolerTemperatureMaxC = dto.CoolerTemperatureMaxC;
        x.FreezerTemperatureTargetC = dto.FreezerTemperatureTargetC;
        x.FreezerTemperatureMinC = dto.FreezerTemperatureMinC;
        x.FreezerTemperatureMaxC = dto.FreezerTemperatureMaxC;
        x.PackProductsPerBoxTarget = dto.PackProductsPerBoxTarget;
        x.PackProductsPerBoxMin = dto.PackProductsPerBoxMin;
        x.PackProductsPerBoxMax = dto.PackProductsPerBoxMax;
        x.PackAverageWeightTargetG = dto.PackAverageWeightTargetG;
        x.PackAverageWeightMinG = dto.PackAverageWeightMinG;
        x.PackAverageWeightMaxG = dto.PackAverageWeightMaxG;
        x.VisToP3DistanceMeters = dto.VisToP3DistanceMeters;
        x.VisTtlOverrideSeconds = dto.VisTtlOverrideSeconds;
    }

    public record ToleranceDto(PointCode Point,
        decimal? WidthMinMm, decimal? WidthMaxMm,
        decimal? LengthMinMm, decimal? LengthMaxMm,
        decimal? HeightMinMm, decimal? HeightMaxMm,
        decimal? VolumeMinMm3, decimal? VolumeMaxMm3,
        decimal? WeightMinG, decimal? WeightMaxG);

    [HttpPut("tolerances")]
    public async Task<IActionResult> ReplaceTolerances(Guid productId, [FromBody] List<ToleranceDto>? items)
    {
        if (items is null) return BadRequest(new { error = "invalid_tolerances", details = new[] { "Tolerance list is required." } });
        var product = await _db.Products.FirstOrDefaultAsync(x => x.Id == productId);
        if (product is null) return NotFound();

        var by = ActorEmail();
        var newTolerances = items.Select(t => new ProductTolerance
        {
            ProductId = productId,
            Point = t.Point,
            WidthMinMm = t.WidthMinMm,
            WidthMaxMm = t.WidthMaxMm,
            LengthMinMm = t.LengthMinMm,
            LengthMaxMm = t.LengthMaxMm,
            HeightMinMm = t.HeightMinMm,
            HeightMaxMm = t.HeightMaxMm,
            VolumeMinMm3 = t.VolumeMinMm3,
            VolumeMaxMm3 = t.VolumeMaxMm3,
            WeightMinG = t.WeightMinG,
            WeightMaxG = t.WeightMaxG,
            CreatedBy = by,
            Source = "ui"
        }).ToList();

        var validation = ProductMasterdataValidator.ValidateTolerances(newTolerances, requireP1P2P3: true);
        if (!validation.IsValid) return BadRequest(new { error = "invalid_tolerances", details = validation.Errors });

        var existing = await _db.ProductTolerances.Where(x => x.ProductId == productId).ToListAsync();
        _db.ProductTolerances.RemoveRange(existing);
        foreach (var tolerance in newTolerances) _db.ProductTolerances.Add(tolerance);

        await _db.SaveChangesAsync();
        await WriteMasterdataAuditAsync("TOLERANCES_REPLACE", productId, new { count = newTolerances.Count, items });
        return Ok();
    }

    public record SegmentDto(int SegmentId, decimal LengthM, decimal TargetSpeedMps);

    [HttpPut("segments")]
    public async Task<IActionResult> ReplaceSegments(Guid productId, [FromBody] List<SegmentDto>? items)
    {
        if (items is null) return BadRequest(new { error = "invalid_segments", details = new[] { "Segment list is required." } });
        var product = await _db.Products.FirstOrDefaultAsync(x => x.Id == productId);
        if (product is null) return NotFound();

        var by = ActorEmail();
        var newSegments = items.Select(s => new ProductSegment
        {
            ProductId = productId,
            SegmentId = s.SegmentId,
            LengthM = s.LengthM,
            TargetSpeedMps = s.TargetSpeedMps,
            CreatedBy = by,
            Source = "ui"
        }).ToList();

        var validation = ProductMasterdataValidator.ValidateSegments(newSegments, requireComplete: true);
        if (!validation.IsValid) return BadRequest(new { error = "invalid_segments", details = validation.Errors });

        var existing = await _db.ProductSegments.Where(x => x.ProductId == productId).ToListAsync();
        _db.ProductSegments.RemoveRange(existing);
        foreach (var segment in newSegments) _db.ProductSegments.Add(segment);

        await _db.SaveChangesAsync();
        await WriteMasterdataAuditAsync("SEGMENTS_REPLACE", productId, new { count = newSegments.Count, items });
        return Ok();
    }

    private string? ActorEmail() => User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value ?? User.Identity?.Name;

    private async Task WriteMasterdataAuditAsync(string action, Guid productId, object payload)
    {
        await _audit.WriteAsync(new AuditLog
        {
            Method = HttpContext.Request.Method,
            Path = HttpContext.Request.Path,
            Action = action,
            UserEmail = ActorEmail(),
            UserRole = User.Claims.FirstOrDefault(c => c.Type.EndsWith("role", StringComparison.OrdinalIgnoreCase))?.Value,
            EntityType = "ProductMasterdata",
            EntityId = productId.ToString("D"),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            StatusCode = StatusCodes.Status200OK,
            DetailJson = AuditService.SafeJson(new { productId, advisoryOnly = true, payload })
        });
    }
}

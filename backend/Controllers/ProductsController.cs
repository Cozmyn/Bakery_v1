using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("products")]
public class ProductsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public ProductsController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [Authorize(Policy = "OperatorOrAdmin")]
    public async Task<IActionResult> List()
    {
        var products = await _db.Products
            .AsNoTracking()
            .OrderBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.IsActive,
                x.PublishedAtUtc,
                x.NominalUnitWeightG_P3,
                x.ProofingMinMinutes,
                x.ProofingMaxMinutes
            })
            .ToListAsync();

        return Ok(products);
    }

    public record CreateProductRequest(string Code, string Name);

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Create([FromBody] CreateProductRequest req)
    {
        var p = new Product
        {
            Code = (req.Code ?? string.Empty).Trim(),
            Name = (req.Name ?? string.Empty).Trim(),
            CreatedBy = User.Identity?.Name ?? User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value,
            Source = "ui"
        };
        var validation = ProductMasterdataValidator.ValidateProduct(p);
        if (!validation.IsValid) return BadRequest(new { error = "invalid_product_masterdata", details = validation.Errors });

        _db.Products.Add(p);
        await _db.SaveChangesAsync();
        await WriteMasterdataAuditAsync("PRODUCT_CREATE", p.Id, new { req.Code, req.Name });
        return Ok(new { p.Id });
    }

    public record UpdateProductRequest(
        string? Name,
        bool? IsActive,
        decimal? CostPerUnit,
        decimal? ValuePerUnit,
        decimal? CostPerHour,
        int? IdealCycleTimeSec,
        decimal? TargetSpeedDefaultMps,
        int? ProofingMinMinutes,
        int? ProofingMaxMinutes,
        decimal? NominalUnitWeightG_P3
    );

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateProductRequest req)
    {
        var p = await _db.Products.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();

        if (req.Name is not null) p.Name = req.Name.Trim();
        if (req.IsActive.HasValue) p.IsActive = req.IsActive.Value;
        p.CostPerUnit = req.CostPerUnit ?? p.CostPerUnit;
        p.ValuePerUnit = req.ValuePerUnit ?? p.ValuePerUnit;
        p.CostPerHour = req.CostPerHour ?? p.CostPerHour;
        p.IdealCycleTimeSec = req.IdealCycleTimeSec ?? p.IdealCycleTimeSec;
        p.TargetSpeedDefaultMps = req.TargetSpeedDefaultMps ?? p.TargetSpeedDefaultMps;
        p.ProofingMinMinutes = req.ProofingMinMinutes ?? p.ProofingMinMinutes;
        p.ProofingMaxMinutes = req.ProofingMaxMinutes ?? p.ProofingMaxMinutes;
        p.NominalUnitWeightG_P3 = req.NominalUnitWeightG_P3 ?? p.NominalUnitWeightG_P3;

        p.UpdatedAtUtc = DateTime.UtcNow;
        p.UpdatedBy = User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value;
        p.Source = "ui";
        p.DataStamp = Guid.NewGuid().ToString("N");

        var validation = ProductMasterdataValidator.ValidateProduct(p);
        if (!validation.IsValid) return BadRequest(new { error = "invalid_product_masterdata", details = validation.Errors });

        await _db.SaveChangesAsync();
        await WriteMasterdataAuditAsync("PRODUCT_UPDATE", id, req);
        return Ok();
    }

    [HttpGet("{id:guid}/readiness")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Readiness(Guid id)
    {
        var p = await _db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();

        var missing = await BuildReadinessIssuesAsync(p);
        return Ok(new { canPublish = missing.Count == 0, missing });
    }

    [HttpPost("{id:guid}/publish")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Publish(Guid id)
    {
        var p = await _db.Products.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();

        var readinessIssues = await BuildReadinessIssuesAsync(p);
        if (readinessIssues.Count > 0)
            return BadRequest(new { error = "Product not ready for production. Masterdata is missing or invalid.", details = readinessIssues });

        p.PublishedAtUtc = DateTime.UtcNow;
        p.UpdatedAtUtc = DateTime.UtcNow;
        p.UpdatedBy = User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value;
        await _db.SaveChangesAsync();
        await WriteMasterdataAuditAsync("PRODUCT_PUBLISH", id, new { p.PublishedAtUtc, readinessValidated = true });

        return Ok();
    }

    public record CopyFromRequest(Guid SourceProductId, string NewCode, string NewName);

    [HttpPost("copy")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Copy([FromBody] CopyFromRequest req)
    {
        var src = await _db.Products
            .Include(x => x.Tolerances)
            .Include(x => x.Segments)
            .Include(x => x.DensityDefaults)
            .Include(x => x.ProcessLimits)
            .Include(x => x.Recipes)
            .FirstOrDefaultAsync(x => x.Id == req.SourceProductId);

        if (src is null) return NotFound();

        var p = new Product
        {
            Code = (req.NewCode ?? string.Empty).Trim(),
            Name = (req.NewName ?? string.Empty).Trim(),
            CostPerUnit = src.CostPerUnit,
            ValuePerUnit = src.ValuePerUnit,
            CostPerHour = src.CostPerHour,
            IdealCycleTimeSec = src.IdealCycleTimeSec,
            TargetSpeedDefaultMps = src.TargetSpeedDefaultMps,
            ProofingMinMinutes = src.ProofingMinMinutes,
            ProofingMaxMinutes = src.ProofingMaxMinutes,
            NominalUnitWeightG_P3 = src.NominalUnitWeightG_P3,
            CreatedBy = User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value,
            Source = "ui"
        };

        _db.Products.Add(p);

        foreach (var t in src.Tolerances)
        {
            _db.ProductTolerances.Add(new ProductTolerance
            {
                ProductId = p.Id,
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
                CreatedBy = p.CreatedBy,
                Source = "ui"
            });
        }

        foreach (var s in src.Segments)
        {
            _db.ProductSegments.Add(new ProductSegment
            {
                ProductId = p.Id,
                SegmentId = s.SegmentId,
                LengthM = s.LengthM,
                TargetSpeedMps = s.TargetSpeedMps,
                CreatedBy = p.CreatedBy,
                Source = "ui"
            });
        }

        if (src.DensityDefaults is not null)
        {
            _db.ProductDensityDefaults.Add(new ProductDensityDefaults
            {
                ProductId = p.Id,
                DensityP1_GPerCm3 = src.DensityDefaults.DensityP1_GPerCm3,
                DensityP2_GPerCm3 = src.DensityDefaults.DensityP2_GPerCm3,
                DensityP3_GPerCm3 = src.DensityDefaults.DensityP3_GPerCm3,
                CreatedBy = p.CreatedBy,
                Source = "ui"
            });
        }


        if (src.ProcessLimits is not null)
        {
            _db.ProductProcessLimits.Add(new ProductProcessLimits
            {
                ProductId = p.Id,
                ProoferTemperatureTargetC = src.ProcessLimits.ProoferTemperatureTargetC,
                ProoferTemperatureMinC = src.ProcessLimits.ProoferTemperatureMinC,
                ProoferTemperatureMaxC = src.ProcessLimits.ProoferTemperatureMaxC,
                ProoferTimeTargetMinutes = src.ProcessLimits.ProoferTimeTargetMinutes,
                ProoferTimeMinMinutes = src.ProcessLimits.ProoferTimeMinMinutes,
                ProoferTimeMaxMinutes = src.ProcessLimits.ProoferTimeMaxMinutes,
                LineSpeedTargetMps = src.ProcessLimits.LineSpeedTargetMps,
                LineSpeedMinMps = src.ProcessLimits.LineSpeedMinMps,
                LineSpeedMaxMps = src.ProcessLimits.LineSpeedMaxMps,
                ProductsPerHourTarget = src.ProcessLimits.ProductsPerHourTarget,
                ProductsPerHourMin = src.ProcessLimits.ProductsPerHourMin,
                ProductsPerHourMax = src.ProcessLimits.ProductsPerHourMax,
                OvenZone1TemperatureTargetC = src.ProcessLimits.OvenZone1TemperatureTargetC,
                OvenZone1TemperatureMinC = src.ProcessLimits.OvenZone1TemperatureMinC,
                OvenZone1TemperatureMaxC = src.ProcessLimits.OvenZone1TemperatureMaxC,
                OvenZone2TemperatureTargetC = src.ProcessLimits.OvenZone2TemperatureTargetC,
                OvenZone2TemperatureMinC = src.ProcessLimits.OvenZone2TemperatureMinC,
                OvenZone2TemperatureMaxC = src.ProcessLimits.OvenZone2TemperatureMaxC,
                OvenZone3TemperatureTargetC = src.ProcessLimits.OvenZone3TemperatureTargetC,
                OvenZone3TemperatureMinC = src.ProcessLimits.OvenZone3TemperatureMinC,
                OvenZone3TemperatureMaxC = src.ProcessLimits.OvenZone3TemperatureMaxC,
                OvenZone4TemperatureTargetC = src.ProcessLimits.OvenZone4TemperatureTargetC,
                OvenZone4TemperatureMinC = src.ProcessLimits.OvenZone4TemperatureMinC,
                OvenZone4TemperatureMaxC = src.ProcessLimits.OvenZone4TemperatureMaxC,
                CoolerTemperatureTargetC = src.ProcessLimits.CoolerTemperatureTargetC,
                CoolerTemperatureMinC = src.ProcessLimits.CoolerTemperatureMinC,
                CoolerTemperatureMaxC = src.ProcessLimits.CoolerTemperatureMaxC,
                FreezerTemperatureTargetC = src.ProcessLimits.FreezerTemperatureTargetC,
                FreezerTemperatureMinC = src.ProcessLimits.FreezerTemperatureMinC,
                FreezerTemperatureMaxC = src.ProcessLimits.FreezerTemperatureMaxC,
                PackProductsPerBoxTarget = src.ProcessLimits.PackProductsPerBoxTarget,
                PackProductsPerBoxMin = src.ProcessLimits.PackProductsPerBoxMin,
                PackProductsPerBoxMax = src.ProcessLimits.PackProductsPerBoxMax,
                PackAverageWeightTargetG = src.ProcessLimits.PackAverageWeightTargetG,
                PackAverageWeightMinG = src.ProcessLimits.PackAverageWeightMinG,
                PackAverageWeightMaxG = src.ProcessLimits.PackAverageWeightMaxG,
                VisToP3DistanceMeters = src.ProcessLimits.VisToP3DistanceMeters,
                VisTtlOverrideSeconds = src.ProcessLimits.VisTtlOverrideSeconds,
                CreatedBy = p.CreatedBy,
                Source = "ui"
            });
        }

        // Copy current recipe (if exists)
        var srcRecipe = await _db.ProductRecipes
            .Include(x => x.Ingredients)
            .FirstOrDefaultAsync(x => x.ProductId == src.Id && x.IsCurrent);
        if (srcRecipe is not null)
        {
            var newRecipe = new ProductRecipe
            {
                ProductId = p.Id,
                Version = 1,
                IsCurrent = true,
                ProductsPerBatch = srcRecipe.ProductsPerBatch,
                CreatedBy = p.CreatedBy,
                Source = "ui"
            };
            _db.ProductRecipes.Add(newRecipe);

            foreach (var ri in srcRecipe.Ingredients)
            {
                _db.RecipeIngredients.Add(new RecipeIngredient
                {
                    RecipeId = newRecipe.Id,
                    IngredientId = ri.IngredientId,
                    Quantity = ri.Quantity,
                    Unit = ri.Unit,
                    CreatedBy = p.CreatedBy,
                    Source = "ui"
                });
            }
        }

        var copyValidation = ProductMasterdataValidator.ValidateProduct(p);
        if (!copyValidation.IsValid) return BadRequest(new { error = "invalid_product_masterdata", details = copyValidation.Errors });

        await _db.SaveChangesAsync();
        await WriteMasterdataAuditAsync("PRODUCT_COPY", p.Id, new { req.SourceProductId, req.NewCode, req.NewName });

        return Ok(new { p.Id });
    }

    private async Task WriteMasterdataAuditAsync(string action, Guid productId, object payload)
    {
        await _audit.WriteAsync(new AuditLog
        {
            Method = HttpContext.Request.Method,
            Path = HttpContext.Request.Path,
            Action = action,
            UserEmail = User.Claims.FirstOrDefault(c => c.Type.Contains("email"))?.Value ?? User.Identity?.Name,
            UserRole = User.Claims.FirstOrDefault(c => c.Type.EndsWith("role", StringComparison.OrdinalIgnoreCase))?.Value,
            EntityType = "ProductMasterdata",
            EntityId = productId.ToString("D"),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            StatusCode = StatusCodes.Status200OK,
            DetailJson = AuditService.SafeJson(new { productId, advisoryOnly = true, payload })
        });
    }

    private async Task<List<string>> BuildReadinessIssuesAsync(Product p)
    {
        var issues = new List<string>();

        issues.AddRange(ProductMasterdataValidator.ValidateProduct(p).Errors);
        if (p.ProofingMinMinutes is null || p.ProofingMaxMinutes is null) issues.Add("Proofing min/max is required.");
        if (p.NominalUnitWeightG_P3 is null) issues.Add("Nominal unit weight (P3) is required.");
        if (p.CostPerUnit is null && p.ValuePerUnit is null && p.CostPerHour is null) issues.Add("Economics (cost/value/cost per hour) is required for value reporting.");
        if (p.IdealCycleTimeSec is null) issues.Add("Ideal cycle time is required.");

        var dens = await _db.ProductDensityDefaults.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == p.Id);
        issues.AddRange(ProductMasterdataValidator.ValidateDensityDefaults(dens ?? new ProductDensityDefaults { ProductId = p.Id, DensityP1_GPerCm3 = 0m, DensityP2_GPerCm3 = 0m, DensityP3_GPerCm3 = 0m }).Errors);
        if (dens is null) issues.Add("Density defaults P1/P2/P3 are required.");

        var processLimits = await _db.ProductProcessLimits.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == p.Id);
        issues.AddRange(ProductMasterdataValidator.ValidateProcessLimits(processLimits, requireComplete: true).Errors);

        var tolerances = await _db.ProductTolerances.AsNoTracking().Where(x => x.ProductId == p.Id).ToListAsync();
        issues.AddRange(ProductMasterdataValidator.ValidateTolerances(tolerances, requireP1P2P3: true).Errors);

        var segments = await _db.ProductSegments.AsNoTracking().Where(x => x.ProductId == p.Id).ToListAsync();
        issues.AddRange(ProductMasterdataValidator.ValidateSegments(segments, requireComplete: true).Errors);

        var recipe = await _db.ProductRecipes.AsNoTracking()
            .Where(x => x.ProductId == p.Id && x.IsCurrent)
            .OrderByDescending(x => x.Version)
            .FirstOrDefaultAsync();
        var ingredientCount = recipe is null ? 0 : await _db.RecipeIngredients.AsNoTracking().CountAsync(x => x.RecipeId == recipe.Id);
        issues.AddRange(ProductMasterdataValidator.ValidateRecipe(recipe, ingredientCount, requireComplete: true).Errors);

        return issues.Distinct().OrderBy(x => x).ToList();
    }


}

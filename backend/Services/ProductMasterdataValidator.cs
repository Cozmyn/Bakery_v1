using Bakery.Api.Models;

namespace Bakery.Api.Services;

/// <summary>
/// Centralised hard validation for product masterdata used by OEE, AI Advisor, packaging analysis,
/// and production readiness. These checks intentionally validate only database/masterdata quality;
/// they do not create recommendations and never modify production-control targets.
/// </summary>
public static class ProductMasterdataValidator
{
    public sealed record ValidationResult(IReadOnlyList<string> Errors)
    {
        public bool IsValid => Errors.Count == 0;
    }

    public static ValidationResult ValidateProduct(Product product)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(product.Code)) errors.Add("Product code is required.");
        if (string.IsNullOrWhiteSpace(product.Name)) errors.Add("Product name is required.");
        if (product.IdealCycleTimeSec is not null && !Between(product.IdealCycleTimeSec.Value, 1, 86_400)) errors.Add("Ideal cycle time must be between 1 second and 24 hours.");
        if (product.TargetSpeedDefaultMps is not null && !Between(product.TargetSpeedDefaultMps.Value, 0.01m, 5m)) errors.Add("Default target line speed must be between 0.01 and 5.00 m/s.");
        if (product.ProofingMinMinutes is not null && !Between(product.ProofingMinMinutes.Value, 1, 720)) errors.Add("Proofing minimum must be between 1 and 720 minutes.");
        if (product.ProofingMaxMinutes is not null && !Between(product.ProofingMaxMinutes.Value, 1, 720)) errors.Add("Proofing maximum must be between 1 and 720 minutes.");
        if (product.ProofingMinMinutes is not null && product.ProofingMaxMinutes is not null && product.ProofingMinMinutes > product.ProofingMaxMinutes) errors.Add("Proofing minimum cannot be greater than proofing maximum.");
        if (product.NominalUnitWeightG_P3 is not null && !Between(product.NominalUnitWeightG_P3.Value, 1m, 5_000m)) errors.Add("Nominal P3 unit weight must be between 1 g and 5,000 g.");
        if (product.CostPerUnit is not null && product.CostPerUnit < 0) errors.Add("Cost per unit cannot be negative.");
        if (product.ValuePerUnit is not null && product.ValuePerUnit < 0) errors.Add("Value per unit cannot be negative.");
        if (product.CostPerHour is not null && product.CostPerHour < 0) errors.Add("Cost per hour cannot be negative.");
        if (product.VisToP3Minutes is not null && !Between(product.VisToP3Minutes.Value, 0, 240)) errors.Add("VIS-to-P3 delay must be between 0 and 240 minutes.");
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateDensityDefaults(ProductDensityDefaults densities)
    {
        var errors = new List<string>();
        RequireBetween(errors, densities.DensityP1_GPerCm3, 0.05m, 2.00m, "P1 density");
        RequireBetween(errors, densities.DensityP2_GPerCm3, 0.05m, 2.00m, "P2 density");
        RequireBetween(errors, densities.DensityP3_GPerCm3, 0.05m, 2.00m, "P3 density");
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateProcessLimits(ProductProcessLimits? limits, bool requireComplete)
    {
        var errors = new List<string>();
        if (limits is null)
        {
            if (requireComplete) errors.Add("Process limits are required for production readiness.");
            return new ValidationResult(errors);
        }

        ValidateRange(errors, limits.ProoferTemperatureMinC, limits.ProoferTemperatureTargetC, limits.ProoferTemperatureMaxC, "Proofer temperature", 0m, 80m, requireComplete);
        ValidateRange(errors, limits.ProoferTimeMinMinutes, limits.ProoferTimeTargetMinutes, limits.ProoferTimeMaxMinutes, "Proofing time", 1m, 720m, requireComplete);
        ValidateRange(errors, limits.LineSpeedMinMps, limits.LineSpeedTargetMps, limits.LineSpeedMaxMps, "Line speed", 0.01m, 5m, requireComplete);
        ValidateRange(errors, limits.ProductsPerHourMin, limits.ProductsPerHourTarget, limits.ProductsPerHourMax, "Products per hour", 1m, 200_000m, requireComplete);
        ValidateRange(errors, limits.OvenZone1TemperatureMinC, limits.OvenZone1TemperatureTargetC, limits.OvenZone1TemperatureMaxC, "Oven zone 1 temperature", 50m, 400m, requireComplete);
        ValidateRange(errors, limits.OvenZone2TemperatureMinC, limits.OvenZone2TemperatureTargetC, limits.OvenZone2TemperatureMaxC, "Oven zone 2 temperature", 50m, 400m, requireComplete);
        ValidateRange(errors, limits.OvenZone3TemperatureMinC, limits.OvenZone3TemperatureTargetC, limits.OvenZone3TemperatureMaxC, "Oven zone 3 temperature", 50m, 400m, requireComplete);
        ValidateRange(errors, limits.OvenZone4TemperatureMinC, limits.OvenZone4TemperatureTargetC, limits.OvenZone4TemperatureMaxC, "Oven zone 4 temperature", 50m, 400m, requireComplete);
        ValidateRange(errors, limits.CoolerTemperatureMinC, limits.CoolerTemperatureTargetC, limits.CoolerTemperatureMaxC, "Cooler temperature", -10m, 25m, requireComplete);
        ValidateRange(errors, limits.FreezerTemperatureMinC, limits.FreezerTemperatureTargetC, limits.FreezerTemperatureMaxC, "Freezer temperature", -50m, 0m, requireComplete);
        ValidateRange(errors, limits.PackProductsPerBoxMin, limits.PackProductsPerBoxTarget, limits.PackProductsPerBoxMax, "Products per box", 1m, 1_000m, requireComplete);
        ValidateRange(errors, limits.PackAverageWeightMinG, limits.PackAverageWeightTargetG, limits.PackAverageWeightMaxG, "Average box weight", 1m, 100_000m, requireComplete);

        if (limits.PackProductsPerBoxTarget.HasValue && !IsWholeNumber(limits.PackProductsPerBoxTarget.Value)) errors.Add("Products per box target must be a whole number.");
        if (limits.PackProductsPerBoxMin.HasValue && !IsWholeNumber(limits.PackProductsPerBoxMin.Value)) errors.Add("Products per box minimum must be a whole number.");
        if (limits.PackProductsPerBoxMax.HasValue && !IsWholeNumber(limits.PackProductsPerBoxMax.Value)) errors.Add("Products per box maximum must be a whole number.");
        if (requireComplete && (!limits.PackProductsPerBoxTarget.HasValue || limits.PackProductsPerBoxTarget <= 0)) errors.Add("Products per box is required for packaging analysis.");
        if (requireComplete && (!limits.VisToP3DistanceMeters.HasValue || limits.VisToP3DistanceMeters.Value <= 0)) errors.Add("VIS-to-P3 distance is required so P3 cohort windows can be computed from encoder speed.");
        if (limits.VisToP3DistanceMeters.HasValue && !Between(limits.VisToP3DistanceMeters.Value, 0.1m, 5_000m)) errors.Add("VIS-to-P3 distance must be between 0.1 and 5,000 meters.");
        if (limits.VisTtlOverrideSeconds.HasValue && !Between(limits.VisTtlOverrideSeconds.Value, 15, 3_600)) errors.Add("VIS TTL override must be between 15 and 3,600 seconds.");

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateTolerances(IReadOnlyCollection<ProductTolerance> tolerances, bool requireP1P2P3)
    {
        var errors = new List<string>();
        var duplicates = tolerances.GroupBy(x => x.Point).Where(g => g.Count() > 1).Select(g => g.Key.ToString()).ToList();
        if (duplicates.Count > 0) errors.Add($"Duplicate tolerance definitions for point(s): {string.Join(", ", duplicates)}.");

        foreach (var t in tolerances)
        {
            ValidateMinMax(errors, t.WidthMinMm, t.WidthMaxMm, $"{t.Point} width", 1m, 1_000m);
            ValidateMinMax(errors, t.LengthMinMm, t.LengthMaxMm, $"{t.Point} length", 1m, 2_000m);
            ValidateMinMax(errors, t.HeightMinMm, t.HeightMaxMm, $"{t.Point} height", 1m, 500m);
            ValidateMinMax(errors, t.VolumeMinMm3, t.VolumeMaxMm3, $"{t.Point} volume", 1m, 2_000_000_000m);
            ValidateMinMax(errors, t.WeightMinG, t.WeightMaxG, $"{t.Point} weight", 1m, 5_000m);

            if (t.Point == PointCode.P3 && (t.LengthMinMm is null || t.LengthMaxMm is null || t.WidthMinMm is null || t.WidthMaxMm is null || t.HeightMinMm is null || t.HeightMaxMm is null))
                errors.Add("P3 dimensional min/max limits are required; P3 compliance must use masterdata dimensions, not estimated weight.");
        }

        if (requireP1P2P3)
        {
            foreach (var point in new[] { PointCode.P1, PointCode.P2, PointCode.P3 })
            {
                if (tolerances.All(x => x.Point != point)) errors.Add($"Tolerance for {point} is required for production readiness.");
            }
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateSegments(IReadOnlyCollection<ProductSegment> segments, bool requireComplete)
    {
        var errors = new List<string>();
        var duplicates = segments.GroupBy(x => x.SegmentId).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0) errors.Add($"Duplicate segment definitions: {string.Join(", ", duplicates)}.");

        foreach (var s in segments)
        {
            if (s.SegmentId < 1 || s.SegmentId > 4) errors.Add($"Segment {s.SegmentId} is invalid; expected 1..4.");
            RequireBetween(errors, s.LengthM, 0.01m, 1_000m, $"Segment {s.SegmentId} length");
            RequireBetween(errors, s.TargetSpeedMps, 0.01m, 5m, $"Segment {s.SegmentId} target speed");
        }

        if (requireComplete)
        {
            foreach (var segmentId in new[] { 1, 2, 3, 4 })
            {
                if (segments.All(x => x.SegmentId != segmentId)) errors.Add($"Segment {segmentId} is required for production readiness.");
            }
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateRecipe(ProductRecipe? recipe, int ingredientCount, bool requireComplete)
    {
        var errors = new List<string>();
        if (recipe is null)
        {
            if (requireComplete) errors.Add("A current recipe is required for production readiness.");
            return new ValidationResult(errors);
        }

        if (recipe.ProductsPerBatch is null || recipe.ProductsPerBatch <= 0) errors.Add("Products per batch is required to convert discarded dough batches into virtual lost breads.");
        else if (!Between(recipe.ProductsPerBatch.Value, 1, 1_000_000)) errors.Add("Products per batch must be between 1 and 1,000,000.");
        if (requireComplete && ingredientCount <= 0) errors.Add("Recipe ingredients are required for production readiness.");
        return new ValidationResult(errors);
    }

    public static IReadOnlyList<string> Combine(params ValidationResult[] results) => results.SelectMany(x => x.Errors).Distinct().ToList();

    private static void ValidateRange(List<string> errors, decimal? min, decimal? target, decimal? max, string label, decimal hardMin, decimal hardMax, bool requireComplete)
    {
        if (requireComplete && (!min.HasValue || !target.HasValue || !max.HasValue))
        {
            errors.Add($"{label} min, target, and max are required.");
            return;
        }

        ValidateMinMax(errors, min, max, label, hardMin, hardMax);
        if (target.HasValue && !Between(target.Value, hardMin, hardMax)) errors.Add($"{label} target must be between {hardMin} and {hardMax}.");
        if (min.HasValue && target.HasValue && min.Value > target.Value) errors.Add($"{label} minimum cannot be greater than target.");
        if (target.HasValue && max.HasValue && target.Value > max.Value) errors.Add($"{label} target cannot be greater than maximum.");
    }

    private static void ValidateMinMax(List<string> errors, decimal? min, decimal? max, string label, decimal hardMin, decimal hardMax)
    {
        if (min.HasValue && !Between(min.Value, hardMin, hardMax)) errors.Add($"{label} minimum must be between {hardMin} and {hardMax}.");
        if (max.HasValue && !Between(max.Value, hardMin, hardMax)) errors.Add($"{label} maximum must be between {hardMin} and {hardMax}.");
        if (min.HasValue && max.HasValue && min.Value > max.Value) errors.Add($"{label} minimum cannot be greater than maximum.");
    }

    private static void RequireBetween(List<string> errors, decimal value, decimal min, decimal max, string label)
    {
        if (!Between(value, min, max)) errors.Add($"{label} must be between {min} and {max}.");
    }

    private static bool Between(decimal value, decimal min, decimal max) => value >= min && value <= max;
    private static bool Between(int value, int min, int max) => value >= min && value <= max;
    private static bool IsWholeNumber(decimal value) => value == decimal.Truncate(value);
}

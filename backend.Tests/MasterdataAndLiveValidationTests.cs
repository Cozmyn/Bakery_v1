using Bakery.Api.Models;
using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class MasterdataAndLiveValidationTests
{
    [Fact]
    public void ProductMasterdataValidator_BlocksInvalidProcessLimitsAndMissingPackagingMasterdata()
    {
        var limits = new ProductProcessLimits
        {
            ProductId = Guid.NewGuid(),
            ProoferTemperatureMinC = 40m,
            ProoferTemperatureTargetC = 38m,
            ProoferTemperatureMaxC = 42m,
            LineSpeedMinMps = -1m,
            LineSpeedTargetMps = 0.8m,
            LineSpeedMaxMps = 1m,
            ProductsPerHourMin = 100m,
            ProductsPerHourTarget = 200m,
            ProductsPerHourMax = 300m,
            PackProductsPerBoxMin = 4m,
            PackProductsPerBoxTarget = null,
            PackProductsPerBoxMax = 6m
        };

        var result = ProductMasterdataValidator.ValidateProcessLimits(limits, requireComplete: true);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("minimum cannot be greater than target", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, e => e.Contains("Line speed minimum", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, e => e.Contains("Products per box", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ProductMasterdataValidator_RequiresP3DimensionsAndProductsPerBatchForReadiness()
    {
        var productId = Guid.NewGuid();
        var tolerances = new[]
        {
            new ProductTolerance { ProductId = productId, Point = PointCode.P1, LengthMinMm = 90m, LengthMaxMm = 110m, WidthMinMm = 40m, WidthMaxMm = 60m, HeightMinMm = 20m, HeightMaxMm = 30m },
            new ProductTolerance { ProductId = productId, Point = PointCode.P2, LengthMinMm = 92m, LengthMaxMm = 116m, WidthMinMm = 42m, WidthMaxMm = 62m, HeightMinMm = 22m, HeightMaxMm = 35m },
            new ProductTolerance { ProductId = productId, Point = PointCode.P3, WeightMinG = 95m, WeightMaxG = 105m }
        };
        var recipe = new ProductRecipe { ProductId = productId, IsCurrent = true, ProductsPerBatch = null };

        var toleranceResult = ProductMasterdataValidator.ValidateTolerances(tolerances, requireP1P2P3: true);
        var recipeResult = ProductMasterdataValidator.ValidateRecipe(recipe, ingredientCount: 2, requireComplete: true);

        Assert.False(toleranceResult.IsValid);
        Assert.Contains(toleranceResult.Errors, e => e.Contains("P3 dimensional min/max", StringComparison.OrdinalIgnoreCase));
        Assert.False(recipeResult.IsValid);
        Assert.Contains(recipeResult.Errors, e => e.Contains("Products per batch", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LiveInputValidator_RejectsImpossibleTelemetryAndAcceptsProcessEvidenceSeparately()
    {
        var run = new Run
        {
            Id = Guid.NewGuid(),
            ProductId = Guid.NewGuid(),
            StartUtc = DateTime.UtcNow.AddMinutes(-30),
            Status = RunStatus.Running
        };
        var ts = DateTime.UtcNow;

        var badTelemetry = LiveInputValidator.ValidateTelemetry(
            prooferTemperatureC: 120m,
            prooferTimeMinutes: 30m,
            lineSpeedMps: 0.8m,
            productsPerHour: 5000m,
            ovenZone1TemperatureC: 180m,
            ovenZone2TemperatureC: 185m,
            ovenZone3TemperatureC: 190m,
            ovenZone4TemperatureC: 195m,
            coolerTemperatureC: 3m,
            freezerTemperatureC: -18m,
            ambientTemperatureC: 23m,
            ambientHumidityPct: 150m,
            sourceDeviceId: "operator:panel-1");

        var timestamp = LiveInputValidator.ValidateTimestamp(ts, run);
        var validPackagingWeight = LiveInputValidator.ValidatePackagingWeight(ts, run, 512m, "box-scale-1");

        Assert.True(timestamp.IsValid);
        Assert.False(badTelemetry.IsValid);
        Assert.Contains(badTelemetry.Errors, e => e.Contains("Proofer temperature", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(badTelemetry.Errors, e => e.Contains("Ambient humidity", StringComparison.OrdinalIgnoreCase));
        Assert.True(validPackagingWeight.IsValid);
    }
}

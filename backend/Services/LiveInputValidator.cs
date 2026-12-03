using System.Text.RegularExpressions;
using Bakery.Api.Models;

namespace Bakery.Api.Services;

/// <summary>
/// Rejects physically impossible live values before they can poison AI windows, OEE, benchmarks,
/// packaging analysis, or recommendations. Values inside hard physical limits but outside process
/// targets remain valid evidence and are handled by downstream deviation logic.
/// </summary>
public static partial class LiveInputValidator
{
    public sealed record ValidationResult(IReadOnlyList<string> Errors)
    {
        public bool IsValid => Errors.Count == 0;
    }

    public static DateTime NormalizeTimestamp(DateTime? tsUtc) => NormalizeUtc(tsUtc ?? DateTime.UtcNow);

    public static ValidationResult ValidateTimestamp(DateTime tsUtc, Run run, TimeSpan? nearStartTolerance = null, TimeSpan? futureTolerance = null, TimeSpan? afterEndTolerance = null)
    {
        var errors = new List<string>();
        var startTolerance = nearStartTolerance ?? TimeSpan.FromMinutes(5);
        var future = futureTolerance ?? TimeSpan.FromMinutes(5);
        var afterEnd = afterEndTolerance ?? TimeSpan.FromHours(4);
        var now = DateTime.UtcNow;

        if (tsUtc < run.StartUtc.Add(-startTolerance)) errors.Add("Timestamp is too far before the active run start.");
        if (tsUtc > now.Add(future)) errors.Add("Timestamp is too far in the future.");
        var latestAllowed = (run.ProductionEndUtc ?? run.EndUtc)?.Add(afterEnd);
        if (latestAllowed.HasValue && tsUtc > latestAllowed.Value) errors.Add("Timestamp is too far after the run production/end window.");
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateTelemetry(decimal? prooferTemperatureC, decimal? prooferTimeMinutes, decimal? lineSpeedMps, decimal? productsPerHour, decimal? ovenZone1TemperatureC, decimal? ovenZone2TemperatureC, decimal? ovenZone3TemperatureC, decimal? ovenZone4TemperatureC, decimal? coolerTemperatureC, decimal? freezerTemperatureC, decimal? ambientTemperatureC, decimal? ambientHumidityPct, string sourceDeviceId)
    {
        var errors = new List<string>();
        ValidateOptional(errors, prooferTemperatureC, 0m, 80m, "Proofer temperature");
        ValidateOptional(errors, prooferTimeMinutes, 1m, 720m, "Proofer time");
        ValidateOptional(errors, lineSpeedMps, 0.01m, 5m, "Line speed");
        ValidateOptional(errors, productsPerHour, 1m, 200_000m, "Products per hour");
        ValidateOptional(errors, ovenZone1TemperatureC, 50m, 400m, "Oven zone 1 temperature");
        ValidateOptional(errors, ovenZone2TemperatureC, 50m, 400m, "Oven zone 2 temperature");
        ValidateOptional(errors, ovenZone3TemperatureC, 50m, 400m, "Oven zone 3 temperature");
        ValidateOptional(errors, ovenZone4TemperatureC, 50m, 400m, "Oven zone 4 temperature");
        ValidateOptional(errors, coolerTemperatureC, -10m, 25m, "Cooler temperature");
        ValidateOptional(errors, freezerTemperatureC, -50m, 0m, "Freezer temperature");
        ValidateOptional(errors, ambientTemperatureC, -10m, 60m, "Ambient temperature");
        ValidateOptional(errors, ambientHumidityPct, 0m, 100m, "Ambient humidity");
        ValidateSourceDevice(errors, sourceDeviceId);
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidatePackagingLoad(DateTime tsUtc, Run run, int productsInBox, int targetProductsInBox, string sourceDeviceId)
    {
        var errors = new List<string>(ValidateTimestamp(tsUtc, run).Errors);
        if (productsInBox <= 0) errors.Add("Products in box must be positive.");
        if (targetProductsInBox <= 0) errors.Add("Target products in box must be positive.");
        if (productsInBox > 1_000) errors.Add("Products in box is above the hard plausibility limit of 1,000.");
        if (targetProductsInBox > 1_000) errors.Add("Target products in box is above the hard plausibility limit of 1,000.");
        ValidateSourceDevice(errors, sourceDeviceId);
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidatePackagingWeight(DateTime tsUtc, Run run, decimal weightG, string sourceDeviceId)
    {
        var errors = new List<string>(ValidateTimestamp(tsUtc, run).Errors);
        if (weightG <= 0) errors.Add("Box weight must be positive.");
        if (weightG > 100_000m) errors.Add("Box weight is above the hard plausibility limit of 100,000 g.");
        ValidateSourceDevice(errors, sourceDeviceId);
        return new ValidationResult(errors);
    }

    public static string NormalizeSourceDeviceId(string? sourceDeviceId, string fallback)
    {
        var value = string.IsNullOrWhiteSpace(sourceDeviceId) ? fallback : sourceDeviceId.Trim();
        return value.Length <= 80 ? value : value[..80];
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

    private static void ValidateOptional(List<string> errors, decimal? value, decimal min, decimal max, string label)
    {
        if (value.HasValue && (value.Value < min || value.Value > max)) errors.Add($"{label} is outside hard physical limits ({min}..{max}).");
    }

    private static void ValidateSourceDevice(List<string> errors, string sourceDeviceId)
    {
        if (string.IsNullOrWhiteSpace(sourceDeviceId)) errors.Add("Source/device ID is required after normalization.");
        if (sourceDeviceId.Length > 80) errors.Add("Source/device ID cannot exceed 80 characters.");
        if (!SourceDeviceRegex().IsMatch(sourceDeviceId)) errors.Add("Source/device ID may contain only letters, numbers, dot, underscore, colon, slash, and dash.");
    }

    [GeneratedRegex("^[A-Za-z0-9._:/-]{1,80}$")]
    private static partial Regex SourceDeviceRegex();
}

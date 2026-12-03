using System.Text.Json;

namespace Bakery.Api.Services;

public sealed record CalculatedAcquisitionFidelity(
    int ExpectedProfileCount,
    int ReadProfileCount,
    int ValidProfileCount,
    int InvalidProfileCount,
    int MissingProfileCount,
    decimal TargetYStepMm,
    decimal? EffectiveYStepMm,
    decimal ProfileFidelityPct,
    decimal ActualOverExpectedPct,
    string DetailFidelityGrade,
    IReadOnlyList<string> QualityFlags);

public static class AcquisitionFidelityCalculator
{
    public const decimal DefaultTargetYStepMm = 0.500m;

    public static CalculatedAcquisitionFidelity CalculateRuler(
        decimal expectedLengthMm,
        decimal? measuredLengthMm,
        int readProfileCount,
        int validProfileCount,
        int invalidProfileCount,
        int droppedFrameCount = 0,
        int missedTriggerCount = 0,
        decimal targetYStepMm = DefaultTargetYStepMm)
    {
        if (targetYStepMm <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetYStepMm), "Target Y step must be greater than zero.");
        }

        var expectedProfileCount = Math.Max(0, (int)Math.Ceiling(expectedLengthMm / targetYStepMm));
        validProfileCount = Math.Max(0, validProfileCount);
        readProfileCount = Math.Max(0, readProfileCount);
        invalidProfileCount = Math.Max(0, invalidProfileCount);

        var denominator = Math.Max(expectedProfileCount, 1);
        var missingProfileCount = Math.Max(expectedProfileCount - validProfileCount, 0);
        var profileFidelityPct = Clamp(Round2(100.0m * validProfileCount / denominator), 0m, 100m);
        var actualOverExpectedPct = Round2(100.0m * readProfileCount / denominator);
        var effectiveYStepMm = measuredLengthMm.HasValue
            ? Math.Round(measuredLengthMm.Value / Math.Max(validProfileCount - 1, 1), 3, MidpointRounding.AwayFromZero)
            : (decimal?)null;

        var grade = profileFidelityPct switch
        {
            >= 98.00m => "A",
            >= 95.00m => "B",
            >= 90.00m => "C",
            _ => "FAIL"
        };

        var flags = new List<string>();
        if (profileFidelityPct < 95.00m) flags.Add("LOW_PROFILE_FIDELITY");
        if (missingProfileCount > 0) flags.Add("MISSING_PROFILES");
        if (invalidProfileCount > 0) flags.Add("INVALID_PROFILES");
        if (droppedFrameCount > 0) flags.Add("DROPPED_FRAMES");
        if (missedTriggerCount > 0) flags.Add("MISSED_TRIGGERS");
        if (effectiveYStepMm.HasValue && effectiveYStepMm.Value > targetYStepMm) flags.Add("Y_STEP_ABOVE_TARGET");

        return new CalculatedAcquisitionFidelity(
            expectedProfileCount,
            readProfileCount,
            validProfileCount,
            invalidProfileCount,
            missingProfileCount,
            targetYStepMm,
            effectiveYStepMm,
            profileFidelityPct,
            actualOverExpectedPct,
            grade,
            flags);
    }

    public static string ToQualityFlagsJson(IReadOnlyList<string> flags) =>
        JsonSerializer.Serialize(flags ?? Array.Empty<string>());

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static decimal Clamp(decimal value, decimal min, decimal max) => Math.Min(Math.Max(value, min), max);
}

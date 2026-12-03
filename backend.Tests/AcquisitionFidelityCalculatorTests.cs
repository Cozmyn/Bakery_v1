using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class AcquisitionFidelityCalculatorTests
{
    [Fact]
    public void CalculateRuler_UsesSpecificationFormula()
    {
        var result = AcquisitionFidelityCalculator.CalculateRuler(
            expectedLengthMm: 420m,
            measuredLengthMm: 420m,
            readProfileCount: 840,
            validProfileCount: 823,
            invalidProfileCount: 17);

        Assert.Equal(840, result.ExpectedProfileCount);
        Assert.Equal(823, result.ValidProfileCount);
        Assert.Equal(17, result.MissingProfileCount);
        Assert.Equal(97.98m, result.ProfileFidelityPct);
        Assert.Equal(100.00m, result.ActualOverExpectedPct);
        Assert.Equal(0.511m, result.EffectiveYStepMm);
        Assert.Equal("B", result.DetailFidelityGrade);
    }

    [Fact]
    public void CalculateRuler_FlagsDroppedFramesAndMissedTriggers()
    {
        var result = AcquisitionFidelityCalculator.CalculateRuler(
            expectedLengthMm: 100m,
            measuredLengthMm: 100m,
            readProfileCount: 180,
            validProfileCount: 170,
            invalidProfileCount: 10,
            droppedFrameCount: 1,
            missedTriggerCount: 2);

        Assert.Equal("FAIL", result.DetailFidelityGrade);
        Assert.Contains("LOW_PROFILE_FIDELITY", result.QualityFlags);
        Assert.Contains("DROPPED_FRAMES", result.QualityFlags);
        Assert.Contains("MISSED_TRIGGERS", result.QualityFlags);
    }

    [Fact]
    public void CalculateRuler_RejectsInvalidTargetStep()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AcquisitionFidelityCalculator.CalculateRuler(
                expectedLengthMm: 100m,
                measuredLengthMm: 100m,
                readProfileCount: 1,
                validProfileCount: 1,
                invalidProfileCount: 0,
                targetYStepMm: 0m));
    }
}

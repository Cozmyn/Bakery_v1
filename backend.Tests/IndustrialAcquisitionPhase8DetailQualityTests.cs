using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionPhase8DetailQualityTests
{
    [Fact]
    public void DetailQuality_WhenOnlyOneProfile_ReturnsNullAndZeroScore()
    {
        var detail = RulerDetailQualityCalculator.ComputeDetailQualityMm(0m, 50m, 1);
        var score = RulerDetailQualityCalculator.ComputeDetailQualityScorePct(detail, 0.5m);

        Assert.Null(detail);
        Assert.Equal(0m, score);
        Assert.Equal("FAIL", RulerDetailQualityCalculator.GradeFromScore(score));
    }

    [Fact]
    public void DetailQuality_AtRequestedHalfMillimeterScoresOneHundredAndGradeA()
    {
        var detail = RulerDetailQualityCalculator.ComputeDetailQualityMm(0m, 50m, 101);
        var score = RulerDetailQualityCalculator.ComputeDetailQualityScorePct(detail, 0.5m);

        Assert.Equal(0.500m, detail);
        Assert.Equal(100m, score);
        Assert.Equal("A", RulerDetailQualityCalculator.GradeFromScore(score));
    }

    [Fact]
    public void DetailQuality_AboveRequestedHalfMillimeterScoresBelowOneHundred()
    {
        var detail = RulerDetailQualityCalculator.ComputeDetailQualityMm(0m, 50m, 51);
        var score = RulerDetailQualityCalculator.ComputeDetailQualityScorePct(detail, 0.5m);

        Assert.Equal(1.000m, detail);
        Assert.Equal(50.00m, score);
        Assert.Equal("FAIL", RulerDetailQualityCalculator.GradeFromScore(score));
    }

    [Fact]
    public void FrameBufferCount_CountsOnlyOverlappingFramesForCandidateWindow()
    {
        var frames = new[]
        {
            new RulerFrameProfileWindow(10, 0, 99),
            new RulerFrameProfileWindow(11, 100, 199),
            new RulerFrameProfileWindow(12, 200, 299)
        };

        var count = RulerPieceSegmentationService.CountOverlappingFrameBuffers(frames, 80, 220);

        Assert.Equal(3, count);
    }

    [Fact]
    public void SplitByProfileGaps_HandlesLongProfileIndexesAndCreatesSeparatePieces()
    {
        var baseProfile = 9_000_000_000L;
        var points = new[]
        {
            Sample(baseProfile, 10m),
            Sample(baseProfile + 1, 11m),
            Sample(baseProfile + 20, 12m),
            Sample(baseProfile + 21, 13m)
        };

        var groups = RulerPieceSegmentationService.SplitByProfileGaps(points, maxGapProfiles: 4);

        Assert.Equal(2, groups.Count);
        Assert.Equal(2, groups[0].Count);
        Assert.Equal(2, groups[1].Count);
    }

    [Fact]
    public void SnapshotSummary_WorstDetailUsesMaximumAndLowestScoreUsesMinimum()
    {
        var details = new[] { 0.400m, 0.800m, 0.600m };
        var scores = details.Select(x => RulerDetailQualityCalculator.ComputeDetailQualityScorePct(x, 0.5m)).ToArray();

        Assert.Equal(0.800m, details.Max());
        Assert.Equal(62.50m, scores.Min());
    }

    private static RulerProfilePointSample Sample(long profileIndex, decimal xMm) => new(
        ProfileIndex: profileIndex,
        XMm: xMm,
        YMm: profileIndex,
        HeightMm: 12m,
        Reflectance: null,
        IsValid: true);
}

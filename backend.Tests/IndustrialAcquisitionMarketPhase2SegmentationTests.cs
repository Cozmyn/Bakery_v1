using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionMarketPhase2SegmentationTests
{
    [Fact]
    public void CalibratedSegmentation_BlocksPieceDetectionWhenBaselineIsMissing()
    {
        var segmenter = new RulerPieceSegmentationService();
        var result = segmenter.Segment(
            "P1_RULER",
            new[] { Sample(1, 10m, 10m, 22m) },
            Options(),
            requestedDetailMm: 0.5m,
            frameWindows: Array.Empty<RulerFrameProfileWindow>(),
            baseline: MissingBaseline("P1_RULER"),
            expectedBeltHeightMm: _ => 0m,
            requireBaseline: true);

        Assert.Empty(result.Candidates);
        Assert.Equal("BLOCKED_BASELINE_REQUIRED", result.SegmentationMode);
    }

    [Fact]
    public void CalibratedSegmentation_TreatsFlatBeltAsEmptyWithHighConfidence()
    {
        var segmenter = new RulerPieceSegmentationService();
        var points = Enumerable.Range(0, 100)
            .Select(i => Sample(i, i % 20, i / 20, 0.4m))
            .ToArray();

        var result = segmenter.Segment(
            "P1_RULER",
            points,
            Options(),
            0.5m,
            Array.Empty<RulerFrameProfileWindow>(),
            ActiveBaseline("P1_RULER"),
            _ => 0m,
            requireBaseline: true);

        Assert.Empty(result.Candidates);
        Assert.True(result.EmptyBeltConfidencePct > 80m);
        Assert.Equal("CALIBRATED_CONNECTED_COMPONENTS", result.SegmentationMode);
    }

    [Fact]
    public void CalibratedSegmentation_DetectsTwoSideBySidePieces()
    {
        var segmenter = new RulerPieceSegmentationService();
        var points = new List<RulerProfilePointSample>();
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++) points.Add(Sample(y, x * 3, y * 3, 14m));
            for (var x = 0; x < 8; x++) points.Add(Sample(y, 220 + x * 3, y * 3, 16m));
        }

        var result = segmenter.Segment(
            "P2_RULER",
            points,
            Options(),
            0.5m,
            new[] { new RulerFrameProfileWindow(1, 0, 99) },
            ActiveBaseline("P2_RULER"),
            _ => 0m,
            requireBaseline: true);

        Assert.Equal(2, result.Candidates.Count);
        Assert.All(result.Candidates, c => Assert.True(c.MaxHeightAboveBeltMm >= 10m));
        Assert.All(result.Candidates, c => Assert.True(c.SegmentationConfidencePct > 50m));
    }

    [Fact]
    public void CalibratedSegmentation_RejectsCrumbsBelowAreaAndSizeThresholds()
    {
        var segmenter = new RulerPieceSegmentationService();
        var points = new[]
        {
            Sample(1, 1m, 1m, 12m),
            Sample(2, 2m, 2m, 13m),
            Sample(3, 3m, 3m, 12m)
        };

        var result = segmenter.Segment(
            "P3_RULER",
            points,
            Options(),
            0.5m,
            Array.Empty<RulerFrameProfileWindow>(),
            ActiveBaseline("P3_RULER"),
            _ => 0m,
            requireBaseline: true);

        Assert.Empty(result.Candidates);
        Assert.NotEmpty(result.RejectedBlobs);
    }

    private static RulerPieceSegmentationOptions Options() => new()
    {
        MinPieceHeightAboveBeltMm = 10m,
        MinCandidatePointCount = 4,
        MinCandidateAreaMm2 = 100m,
        MinCandidateWidthMm = 10m,
        MinCandidateLengthMm = 10m,
        MinValidProfileCount = 2,
        GridCellXmm = 12m,
        GridCellYmm = 12m,
        EmptyBeltMaxNoiseHeightMm = 3m
    };

    private static Calibration3DBeltBaselineSnapshot ActiveBaseline(string deviceKey) => new(
        deviceKey, "ACTIVE", "test-baseline", DateTime.UtcNow, "test", 100, 0m, 0m, 0m, 0m, 0.5m, 0.1m, 0.2m, "OK", "test baseline");

    private static Calibration3DBeltBaselineSnapshot MissingBaseline(string deviceKey) => new(
        deviceKey, "MISSING", null, null, null, 0, 0m, 0m, 0m, null, null, null, null, "NOT_CALIBRATED", "missing");

    private static RulerProfilePointSample Sample(long profile, decimal x, decimal y, decimal height) => new(
        ProfileIndex: profile,
        XMm: x,
        YMm: y,
        HeightMm: height,
        Reflectance: null,
        IsValid: true);
}

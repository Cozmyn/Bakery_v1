using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;

namespace Bakery.Acquisition.Edge.Services;

public sealed class RulerPieceSegmentationService
{
    public RulerSegmentationResult Segment(
        string deviceKey,
        IReadOnlyList<RulerProfilePointSample> points,
        RulerPieceSegmentationOptions options,
        decimal requestedDetailMm,
        IReadOnlyList<RulerFrameProfileWindow> frameWindows,
        Calibration3DBeltBaselineSnapshot? baseline,
        Func<RulerProfilePointSample, decimal> expectedBeltHeightMm,
        bool requireBaseline)
    {
        var thresholds = Thresholds(options);
        var hasActiveBaseline = baseline is not null && string.Equals(baseline.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase);
        var segmentationMode = hasActiveBaseline ? "CALIBRATED_CONNECTED_COMPONENTS" : requireBaseline ? "BLOCKED_BASELINE_REQUIRED" : "ABSOLUTE_Z_FALLBACK";

        if (!hasActiveBaseline && requireBaseline)
        {
            return new RulerSegmentationResult(Array.Empty<RulerPieceCandidate>(), Array.Empty<RulerRejectedBlob>(), 0m, segmentationMode);
        }

        var valid = points.Where(x => x.IsValid).ToArray();
        if (valid.Length == 0)
        {
            return new RulerSegmentationResult(Array.Empty<RulerPieceCandidate>(), Array.Empty<RulerRejectedBlob>(), 100m, segmentationMode);
        }

        var enriched = valid.Select(point => new EnrichedPoint(point, HeightAboveBelt(point, hasActiveBaseline, expectedBeltHeightMm))).ToArray();
        var active = enriched.Where(x => x.HeightAboveBeltMm >= thresholds.MinPieceHeightAboveBeltMm).ToArray();
        var maxNoise = enriched.Length == 0 ? 0m : enriched.Max(x => x.HeightAboveBeltMm);
        var emptyConfidence = ComputeEmptyBeltConfidence(active.Length, maxNoise, thresholds.EmptyBeltMaxNoiseHeightMm);
        if (active.Length == 0)
        {
            return new RulerSegmentationResult(Array.Empty<RulerPieceCandidate>(), Array.Empty<RulerRejectedBlob>(), emptyConfidence, segmentationMode);
        }

        var components = ConnectedComponents(active, options).SelectMany(component => SplitByProfileGaps(component.Select(x => x.Point).ToArray(), options.MaxInactiveGapProfiles)
            .Select(group => group.Select(p => new EnrichedPoint(p, HeightAboveBelt(p, hasActiveBaseline, expectedBeltHeightMm))).ToArray()))
            .ToArray();

        var candidates = new List<RulerPieceCandidate>();
        var rejected = new List<RulerRejectedBlob>();
        var ordinal = 1;
        foreach (var component in components)
        {
            if (component.Length == 0) continue;
            var candidate = BuildCandidate(deviceKey, component, options, requestedDetailMm, frameWindows, baseline, segmentationMode, ordinal);
            var rejection = RejectionReason(candidate, options);
            if (rejection is null)
            {
                candidates.Add(candidate);
                ordinal++;
            }
            else
            {
                rejected.Add(new RulerRejectedBlob(
                    DeviceKey: deviceKey,
                    ProfileStartIndex: candidate.ProfileStartIndex,
                    ProfileEndIndex: candidate.ProfileEndIndex,
                    MinXmm: candidate.MinXmm,
                    MaxXmm: candidate.MaxXmm,
                    MinYmm: candidate.MinYmm,
                    MaxYmm: candidate.MaxYmm,
                    MaxHeightAboveBeltMm: candidate.MaxHeightAboveBeltMm,
                    PointCount: candidate.PointCount,
                    Reason: rejection));
            }
        }

        return new RulerSegmentationResult(candidates, rejected, emptyConfidence, segmentationMode);
    }

    public static Calibration3DSegmentationThresholds Thresholds(RulerPieceSegmentationOptions options) => new(
        MinPieceHeightAboveBeltMm: options.MinPieceHeightAboveBeltMm > 0 ? options.MinPieceHeightAboveBeltMm : options.MinPieceHeightMm,
        MaxInactiveGapProfiles: options.MaxInactiveGapProfiles,
        XClusterGapMm: options.XClusterGapMm,
        MinCandidatePointCount: options.MinCandidatePointCount,
        MinCandidateAreaMm2: options.MinCandidateAreaMm2,
        MinCandidateWidthMm: options.MinCandidateWidthMm,
        MinCandidateLengthMm: options.MinCandidateLengthMm,
        MinValidProfileCount: options.MinValidProfileCount,
        EmptyBeltMaxNoiseHeightMm: options.EmptyBeltMaxNoiseHeightMm);

    public static int CountOverlappingFrameBuffers(IReadOnlyList<RulerFrameProfileWindow> frameWindows, long profileStart, long profileEnd)
    {
        return frameWindows.Count(window => window.ProfileStartIndex <= profileEnd && window.ProfileEndIndex >= profileStart);
    }

    public static IReadOnlyList<IReadOnlyList<RulerProfilePointSample>> SplitByProfileGaps(IReadOnlyList<RulerProfilePointSample> points, int maxGapProfiles)
    {
        var groups = new List<IReadOnlyList<RulerProfilePointSample>>();
        var current = new List<RulerProfilePointSample>();
        long? lastProfile = null;
        var gap = (long)maxGapProfiles + 1L;

        foreach (var point in points.OrderBy(x => x.ProfileIndex).ThenBy(x => x.XMm))
        {
            if (lastProfile.HasValue)
            {
                var diff = point.ProfileIndex - lastProfile.Value;
                if (diff > gap && current.Count > 0)
                {
                    groups.Add(current);
                    current = new List<RulerProfilePointSample>();
                }
            }
            current.Add(point);
            lastProfile = point.ProfileIndex;
        }

        if (current.Count > 0) groups.Add(current);
        return groups;
    }

    public static IReadOnlyList<IReadOnlyList<RulerProfilePointSample>> SplitByXGap(IReadOnlyList<RulerProfilePointSample> points, decimal maxGapMm)
    {
        var ordered = points.OrderBy(x => x.XMm).ToArray();
        var groups = new List<IReadOnlyList<RulerProfilePointSample>>();
        var current = new List<RulerProfilePointSample>();
        decimal? lastX = null;

        foreach (var point in ordered)
        {
            if (lastX.HasValue && point.XMm - lastX.Value > maxGapMm && current.Count > 0)
            {
                groups.Add(current);
                current = new List<RulerProfilePointSample>();
            }
            current.Add(point);
            lastX = point.XMm;
        }

        if (current.Count > 0) groups.Add(current);
        return groups;
    }

    private static RulerPieceCandidate BuildCandidate(
        string deviceKey,
        IReadOnlyList<EnrichedPoint> component,
        RulerPieceSegmentationOptions options,
        decimal requestedDetailMm,
        IReadOnlyList<RulerFrameProfileWindow> frameWindows,
        Calibration3DBeltBaselineSnapshot? baseline,
        string segmentationMode,
        int ordinal)
    {
        var profileStart = component.Min(x => x.Point.ProfileIndex);
        var profileEnd = component.Max(x => x.Point.ProfileIndex);
        var minY = component.Min(x => x.Point.YMm);
        var maxY = component.Max(x => x.Point.YMm);
        var minX = component.Min(x => x.Point.XMm);
        var maxX = component.Max(x => x.Point.XMm);
        var readProfileCount = component.Select(x => x.Point.ProfileIndex).Distinct().Count();
        var readFrameBufferCount = CountOverlappingFrameBuffers(frameWindows, profileStart, profileEnd);
        var detailQualityMm = RulerDetailQualityCalculator.ComputeDetailQualityMm(minY, maxY, readProfileCount);
        var detailQualityScorePct = RulerDetailQualityCalculator.ComputeDetailQualityScorePct(detailQualityMm, requestedDetailMm);
        var width = Math.Max(0m, maxX - minX);
        var length = Math.Max(0m, maxY - minY);
        var area = Math.Round(width * length, 3, MidpointRounding.AwayFromZero);
        var confidence = ComputeCandidateConfidence(component.Count, readProfileCount, width, length, area, component.Max(x => x.HeightAboveBeltMm), options);
        var thresholds = Thresholds(options);

        return new RulerPieceCandidate(
            PieceLocalId: $"{deviceKey}-CAL-{ordinal:0000}",
            DeviceKey: deviceKey,
            ProfileStartIndex: profileStart,
            ProfileEndIndex: profileEnd,
            MinXmm: minX,
            MaxXmm: maxX,
            MinYmm: minY,
            MaxYmm: maxY,
            MaxHeightMm: component.Max(x => x.Point.HeightMm),
            PointCount: component.Count,
            ReadFrameBufferCount: readFrameBufferCount,
            ReadProfileCount: readProfileCount,
            RequestedDetailMm: requestedDetailMm,
            DetailQualityMm: detailQualityMm,
            DetailQualityScorePct: detailQualityScorePct,
            DetailQualityGrade: RulerDetailQualityCalculator.GradeFromScore(detailQualityScorePct),
            MeetsRequestedDetail: detailQualityMm.HasValue && detailQualityMm.Value <= requestedDetailMm,
            DetectionRule: $"{segmentationMode}; heightAboveBelt>={thresholds.MinPieceHeightAboveBeltMm:0.###}mm; area>={options.MinCandidateAreaMm2:0.###}mm2; width>={options.MinCandidateWidthMm:0.###}mm; length>={options.MinCandidateLengthMm:0.###}mm; requestedYStep<={requestedDetailMm:0.###}mm",
            MaxHeightAboveBeltMm: component.Max(x => x.HeightAboveBeltMm),
            WidthMm: width,
            LengthMm: length,
            ApproxAreaMm2: area,
            ValidProfileCount: readProfileCount,
            SegmentationConfidencePct: confidence,
            BeltBaselineStatus: baseline?.Status ?? "MISSING",
            BeltBaselineVersion: baseline?.CalibrationVersion);
    }

    private static string? RejectionReason(RulerPieceCandidate candidate, RulerPieceSegmentationOptions options)
    {
        if (candidate.PointCount < options.MinCandidatePointCount) return "REJECTED_POINT_COUNT_BELOW_THRESHOLD";
        if (candidate.ValidProfileCount < options.MinValidProfileCount) return "REJECTED_VALID_PROFILE_COUNT_BELOW_THRESHOLD";
        if (candidate.WidthMm < options.MinCandidateWidthMm) return "REJECTED_WIDTH_BELOW_THRESHOLD";
        if (candidate.LengthMm < options.MinCandidateLengthMm) return "REJECTED_LENGTH_BELOW_THRESHOLD";
        if (candidate.ApproxAreaMm2 < options.MinCandidateAreaMm2) return "REJECTED_AREA_BELOW_THRESHOLD";
        return null;
    }

    private static IReadOnlyList<IReadOnlyList<EnrichedPoint>> ConnectedComponents(IReadOnlyList<EnrichedPoint> points, RulerPieceSegmentationOptions options)
    {
        var cellX = Math.Max(0.1m, options.GridCellXmm);
        var cellY = Math.Max(0.1m, options.GridCellYmm);
        var cells = new Dictionary<(long X, long Y), List<EnrichedPoint>>();
        foreach (var point in points)
        {
            var key = ((long)Math.Floor((double)(point.Point.XMm / cellX)), (long)Math.Floor((double)(point.Point.YMm / cellY)));
            if (!cells.TryGetValue(key, out var list))
            {
                list = new List<EnrichedPoint>();
                cells[key] = list;
            }
            list.Add(point);
        }

        var visited = new HashSet<(long X, long Y)>();
        var components = new List<IReadOnlyList<EnrichedPoint>>();
        foreach (var key in cells.Keys.OrderBy(x => x.Y).ThenBy(x => x.X))
        {
            if (!visited.Add(key)) continue;
            var queue = new Queue<(long X, long Y)>();
            var component = new List<EnrichedPoint>();
            queue.Enqueue(key);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                component.AddRange(cells[current]);
                for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var next = (current.X + dx, current.Y + dy);
                    if (cells.ContainsKey(next) && visited.Add(next)) queue.Enqueue(next);
                }
            }
            components.Add(component);
        }
        return components;
    }

    private static decimal HeightAboveBelt(RulerProfilePointSample point, bool hasBaseline, Func<RulerProfilePointSample, decimal> expectedBeltHeightMm)
    {
        var expected = hasBaseline ? expectedBeltHeightMm(point) : 0m;
        return Math.Max(0m, point.HeightMm - expected);
    }

    private static decimal ComputeEmptyBeltConfidence(int activePointCount, decimal maxNoiseHeight, decimal noiseThreshold)
    {
        if (activePointCount > 0) return 0m;
        if (noiseThreshold <= 0m) return 100m;
        var score = 100m - Math.Clamp(maxNoiseHeight / noiseThreshold * 100m, 0m, 100m);
        return Math.Round(score, 2, MidpointRounding.AwayFromZero);
    }

    private static decimal ComputeCandidateConfidence(int pointCount, int validProfileCount, decimal width, decimal length, decimal area, decimal maxHeightAboveBelt, RulerPieceSegmentationOptions options)
    {
        var pointScore = Math.Min(1m, pointCount / (decimal)Math.Max(1, options.MinCandidatePointCount * 4));
        var profileScore = Math.Min(1m, validProfileCount / (decimal)Math.Max(1, options.MinValidProfileCount * 4));
        var widthScore = Math.Min(1m, width / Math.Max(1m, options.MinCandidateWidthMm * 2m));
        var lengthScore = Math.Min(1m, length / Math.Max(1m, options.MinCandidateLengthMm * 2m));
        var areaScore = Math.Min(1m, area / Math.Max(1m, options.MinCandidateAreaMm2 * 2m));
        var heightScore = Math.Min(1m, maxHeightAboveBelt / Math.Max(1m, options.MinPieceHeightAboveBeltMm * 2m));
        return Math.Round((pointScore + profileScore + widthScore + lengthScore + areaScore + heightScore) / 6m * 100m, 2, MidpointRounding.AwayFromZero);
    }

    private sealed record EnrichedPoint(RulerProfilePointSample Point, decimal HeightAboveBeltMm);
}

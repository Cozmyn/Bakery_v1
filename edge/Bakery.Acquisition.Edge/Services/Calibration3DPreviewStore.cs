using System.Collections.Concurrent;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Microsoft.Extensions.Options;

namespace Bakery.Acquisition.Edge.Services;

public interface ICalibration3DPreviewStore
{
    Calibration3DPreviewState GetState();

    Calibration3DPreviewSnapshot GetSnapshot(string deviceKey);

    Calibration3DPreviewState Enable(string requestedBy, string reason);

    Calibration3DPreviewState Disable(string requestedBy, string reason);

    Calibration3DPreviewState Pause(string requestedBy, string reason);

    Calibration3DPreviewState Resume(string requestedBy, string reason);

    Calibration3DPreviewState RequestNextLine(string requestedBy, string reason, string? deviceKey);

    void ObserveRulerFrame(EdgeDeviceOptions device, RulerFrameBufferEnvelope frame);
}

public sealed class Calibration3DPreviewStore : ICalibration3DPreviewStore
{
    private readonly IOptionsMonitor<EdgeAcquisitionOptions> _options;
    private readonly RulerPieceSegmentationService _segmenter;
    private readonly IRulerBeltBaselineStore _beltBaselines;
    private readonly ILogger<Calibration3DPreviewStore> _logger;
    private readonly ConcurrentDictionary<string, DeviceAccumulation> _accumulations = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Calibration3DPreviewSnapshot> _snapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _nextLineRequested = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _stateLock = new();
    private bool _enabled;
    private bool _paused;
    private DateTime? _lastCommandAtUtc;
    private string? _lastCommandBy;
    private string? _lastCommandReason;

    public Calibration3DPreviewStore(
        IOptionsMonitor<EdgeAcquisitionOptions> options,
        RulerPieceSegmentationService segmenter,
        IRulerBeltBaselineStore beltBaselines,
        ILogger<Calibration3DPreviewStore> logger)
    {
        _options = options;
        _segmenter = segmenter;
        _beltBaselines = beltBaselines;
        _logger = logger;
        _enabled = options.CurrentValue.Calibration3DPreview.EnabledOnStartup;
        _paused = false;

        foreach (var device in RulerDevices())
        {
            _snapshots[device.DeviceKey] = EmptySnapshot(device.DeviceKey, _enabled ? "WAITING_FOR_FULL_LINE" : "DISABLED", _enabled
                ? "3D calibration preview is enabled and waiting for a full Ruler line with SDK preview samples."
                : "3D calibration preview is disabled. No preview samples are collected or processed.");
        }
    }

    public Calibration3DPreviewState Enable(string requestedBy, string reason)
    {
        lock (_stateLock)
        {
            _enabled = true;
            _paused = false;
            RememberCommand(requestedBy, reason);
        }

        ResetRulerSnapshots("WAITING_FOR_FULL_LINE", "3D calibration preview re-enabled. Waiting for the next full Ruler line with SDK preview samples.");

        _logger.LogInformation("Admin enabled 3D calibration preview; requestedBy={RequestedBy}; reason={Reason}", requestedBy, reason);
        return GetState();
    }

    public Calibration3DPreviewState Disable(string requestedBy, string reason)
    {
        lock (_stateLock)
        {
            _enabled = false;
            _paused = false;
            RememberCommand(requestedBy, reason);
        }

        _accumulations.Clear();
        _nextLineRequested.Clear();
        foreach (var device in RulerDevices())
        {
            _snapshots[device.DeviceKey] = EmptySnapshot(device.DeviceKey, "DISABLED", "3D calibration preview is disabled. Edge will not collect, decimate, segment or render point samples.");
        }

        _logger.LogInformation("Admin disabled 3D calibration preview; requestedBy={RequestedBy}; reason={Reason}", requestedBy, reason);
        return GetState();
    }

    public Calibration3DPreviewState Pause(string requestedBy, string reason)
    {
        lock (_stateLock)
        {
            _paused = true;
            RememberCommand(requestedBy, reason);
        }

        _logger.LogInformation("Admin paused 3D calibration preview; requestedBy={RequestedBy}; reason={Reason}", requestedBy, reason);
        return GetState();
    }

    public Calibration3DPreviewState Resume(string requestedBy, string reason)
    {
        lock (_stateLock)
        {
            _enabled = true;
            _paused = false;
            RememberCommand(requestedBy, reason);
        }

        foreach (var device in RulerDevices())
        {
            _snapshots.AddOrUpdate(device.DeviceKey,
                _ => EmptySnapshot(device.DeviceKey, "WAITING_FOR_FULL_LINE", "3D calibration preview resumed. Waiting for the next full Ruler line with SDK preview samples."),
                (_, existing) => existing.DecimatedPointCount > 0 ? existing : EmptySnapshot(device.DeviceKey, "WAITING_FOR_FULL_LINE", "3D calibration preview resumed. Waiting for the next full Ruler line with SDK preview samples."));
        }

        _logger.LogInformation("Admin resumed 3D calibration preview; requestedBy={RequestedBy}; reason={Reason}", requestedBy, reason);
        return GetState();
    }

    public Calibration3DPreviewState RequestNextLine(string requestedBy, string reason, string? deviceKey)
    {
        lock (_stateLock)
        {
            _enabled = true;
            _paused = false;
            RememberCommand(requestedBy, reason);
        }

        var targets = string.IsNullOrWhiteSpace(deviceKey)
            ? RulerDevices().Select(x => x.DeviceKey)
            : new[] { deviceKey.Trim() };

        foreach (var target in targets)
        {
            _nextLineRequested[target] = true;
        }

        _logger.LogInformation("Admin requested next full-line 3D calibration snapshot; deviceKey={DeviceKey}; requestedBy={RequestedBy}; reason={Reason}", deviceKey ?? "ALL_RULERS", requestedBy, reason);
        return GetState();
    }

    public Calibration3DPreviewState GetState()
    {
        var devices = RulerDevices().Select(device =>
        {
            var snapshot = GetSnapshot(device.DeviceKey);
            return new Calibration3DDevicePreviewSummary(
                DeviceKey: device.DeviceKey,
                Status: snapshot.Status,
                LastSnapshotUtc: snapshot.DecimatedPointCount > 0 ? snapshot.GeneratedAtUtc : null,
                LastLineId: snapshot.LineId,
                LastProfileStartIndex: snapshot.ProfileStartIndex,
                LastProfileEndIndex: snapshot.ProfileEndIndex,
                PointCount: snapshot.DecimatedPointCount,
                PieceCandidateCount: snapshot.PieceCandidates.Count,
                RejectedBlobCount: snapshot.RejectedBlobs.Count,
                WorstPieceDetailQualityMm: snapshot.PieceCandidates.Where(x => x.DetailQualityMm.HasValue).Select(x => x.DetailQualityMm).DefaultIfEmpty(null).Max(),
                LowestPieceDetailQualityScorePct: snapshot.PieceCandidates.Count > 0 ? snapshot.PieceCandidates.Min(x => x.DetailQualityScorePct) : null,
                EmptyBeltConfidencePct: snapshot.EmptyBeltConfidencePct,
                BeltBaselineStatus: snapshot.BeltBaseline?.Status ?? _beltBaselines.Get(device.DeviceKey).Status,
                BeltBaselineVersion: snapshot.BeltBaseline?.CalibrationVersion ?? _beltBaselines.Get(device.DeviceKey).CalibrationVersion,
                SegmentationMode: snapshot.SegmentationMode,
                Message: snapshot.Message);
        }).ToArray();

        return new Calibration3DPreviewState(
            Enabled: _enabled,
            Paused: _paused,
            RefreshMode: _options.CurrentValue.Calibration3DPreview.RefreshMode,
            LastCommandAtUtc: _lastCommandAtUtc,
            LastCommandBy: _lastCommandBy,
            LastCommandReason: _lastCommandReason,
            SupportedDeviceKeys: RulerDevices().Select(x => x.DeviceKey).ToArray(),
            Baselines: _beltBaselines.GetAll(),
            Devices: devices);
    }

    public Calibration3DPreviewSnapshot GetSnapshot(string deviceKey)
    {
        if (!RulerDevices().Any(x => string.Equals(x.DeviceKey, deviceKey, StringComparison.OrdinalIgnoreCase)))
        {
            return EmptySnapshot(deviceKey, "NOT_SUPPORTED", "3D calibration preview is supported only for P1_RULER, P2_RULER and P3_RULER.");
        }

        if (!_enabled)
        {
            return EmptySnapshot(deviceKey, "DISABLED", "3D calibration preview is disabled. No server or Edge preview work is performed.");
        }

        if (_snapshots.TryGetValue(deviceKey, out var snapshot))
        {
            return _paused
                ? snapshot with { Paused = true, Message = snapshot.DecimatedPointCount > 0 ? "Preview is paused on the current 3D view." : "Preview is paused before any 3D line snapshot was captured." }
                : snapshot;
        }

        return EmptySnapshot(deviceKey, "WAITING_FOR_FULL_LINE", "Waiting for a full product-line read from the Ruler SDK adapter.");
    }

    public void ObserveRulerFrame(EdgeDeviceOptions device, RulerFrameBufferEnvelope frame)
    {
        if (!_enabled || _paused || device.Kind != EdgeDeviceKind.Ruler3D)
        {
            return;
        }

        var previewOptions = _options.CurrentValue.Calibration3DPreview;
        if (frame.PreviewSamples.Count == 0)
        {
            _snapshots.AddOrUpdate(device.DeviceKey,
                _ => EmptySnapshot(device.DeviceKey, "WAITING_FOR_SDK_PREVIEW_SAMPLES", "The SICK SDK adapter has not provided decimated height-map preview samples. No fake 3D data is generated."),
                (_, existing) => existing.DecimatedPointCount > 0 ? existing : EmptySnapshot(device.DeviceKey, "WAITING_FOR_SDK_PREVIEW_SAMPLES", "The SICK SDK adapter has not provided decimated height-map preview samples. No fake 3D data is generated."));
            return;
        }

        var accumulation = _accumulations.GetOrAdd(device.DeviceKey, _ => new DeviceAccumulation(frame.ProfileStartIndex, frame.TsUtc));
        lock (accumulation.Lock)
        {
            accumulation.FrameBufferCount++;
            accumulation.FrameWindows.Add(new RulerFrameProfileWindow(frame.FrameId, frame.ProfileStartIndex, frame.ProfileEndIndex));
            accumulation.LineId ??= frame.LineId;
            accumulation.ProfileStartIndex = Math.Min(accumulation.ProfileStartIndex, frame.ProfileStartIndex);
            accumulation.ProfileEndIndex = Math.Max(accumulation.ProfileEndIndex, frame.ProfileEndIndex);
            accumulation.LastSeenUtc = frame.TsUtc;
            AddBoundedSamples(accumulation, frame.PreviewSamples, previewOptions.MaxSamplesPerLine);

            var autoComplete = previewOptions.AutoCompleteAfterProfiles > 0 &&
                               accumulation.ProfileEndIndex - accumulation.ProfileStartIndex + 1 >= previewOptions.AutoCompleteAfterProfiles;
            var requested = _nextLineRequested.TryGetValue(device.DeviceKey, out var wanted) && wanted;
            var lineComplete = frame.IsLineComplete || IsMetadataTrue(frame, "LineComplete") || autoComplete;

            if (!lineComplete)
            {
                _snapshots[device.DeviceKey] = EmptySnapshot(device.DeviceKey, "COLLECTING_FULL_LINE", $"Collecting 3D preview samples for the next full line. {accumulation.Samples.Count} sample(s) buffered.");
                return;
            }

            if (requested)
            {
                _nextLineRequested[device.DeviceKey] = false;
            }

            var points = Decimate(accumulation.Samples, previewOptions.MaxPointsPerDeviceSnapshot);
            if (_beltBaselines.TryCompleteRequestedCapture(device.DeviceKey, points, out var capturedBaseline))
            {
                _logger.LogInformation("Completed empty-belt baseline capture for {DeviceKey}; version={Version}; samples={Samples}", device.DeviceKey, capturedBaseline.CalibrationVersion, capturedBaseline.SampleCount);
            }

            var targetYStepMm = device.TargetYStepMm ?? 0.500m;
            var baseline = _beltBaselines.Get(device.DeviceKey);
            var segmentation = _segmenter.Segment(
                device.DeviceKey,
                points,
                previewOptions.PieceSegmentation,
                targetYStepMm,
                accumulation.FrameWindows,
                baseline,
                point => _beltBaselines.ExpectedHeightMm(device.DeviceKey, point),
                previewOptions.RequireBeltBaselineForPieceDetection);
            var bounds = ComputeBounds(points);
            var thresholds = RulerPieceSegmentationService.Thresholds(previewOptions.PieceSegmentation);
            var lineId = frame.LineId ?? accumulation.LineId ?? $"profiles-{accumulation.ProfileStartIndex}-{accumulation.ProfileEndIndex}";
            var blockedByBaseline = previewOptions.RequireBeltBaselineForPieceDetection && !string.Equals(baseline.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase);

            _snapshots[device.DeviceKey] = new Calibration3DPreviewSnapshot(
                DeviceKey: device.DeviceKey,
                Status: blockedByBaseline ? "BASELINE_REQUIRED" : points.Count > 0 ? "READY" : "NO_VALID_POINTS",
                Message: blockedByBaseline
                    ? "A full line was captured, but calibrated piece detection is blocked until an empty-belt baseline is captured for this Ruler."
                    : points.Count > 0
                        ? $"Captured full-line calibration preview with {points.Count} decimated points, {segmentation.Candidates.Count} accepted piece candidate(s), {segmentation.RejectedBlobs.Count} rejected blob(s), and {segmentation.EmptyBeltConfidencePct:0.##}% empty-belt confidence."
                        : $"A full line completed but no valid preview points passed the calibrated height-above-belt / validity thresholds.",
                GeneratedAtUtc: DateTime.UtcNow,
                RefreshMode: previewOptions.RefreshMode,
                Enabled: _enabled,
                Paused: _paused,
                LineId: lineId,
                ProfileStartIndex: accumulation.ProfileStartIndex,
                ProfileEndIndex: accumulation.ProfileEndIndex,
                TargetYStepMm: targetYStepMm,
                SourceFrameBufferCount: accumulation.FrameBufferCount,
                SourceSampleCount: accumulation.Samples.Count,
                DecimatedPointCount: points.Count,
                Bounds: bounds,
                Points: points,
                PieceCandidates: segmentation.Candidates,
                RejectedBlobs: segmentation.RejectedBlobs,
                BeltBaseline: baseline,
                Thresholds: thresholds,
                EmptyBeltConfidencePct: segmentation.EmptyBeltConfidencePct,
                SegmentationMode: segmentation.SegmentationMode);

            _accumulations.TryRemove(device.DeviceKey, out _);
        }
    }

    private void ResetRulerSnapshots(string status, string message)
    {
        _accumulations.Clear();
        _nextLineRequested.Clear();
        foreach (var device in RulerDevices())
        {
            _snapshots[device.DeviceKey] = EmptySnapshot(device.DeviceKey, status, message);
        }
    }

    private void RememberCommand(string requestedBy, string reason)
    {
        _lastCommandAtUtc = DateTime.UtcNow;
        _lastCommandBy = string.IsNullOrWhiteSpace(requestedBy) ? "unknown" : requestedBy;
        _lastCommandReason = string.IsNullOrWhiteSpace(reason) ? "No reason provided" : reason;
    }

    private IReadOnlyList<EdgeDeviceOptions> RulerDevices() => _options.CurrentValue.EnabledDevices()
        .Where(x => x.Kind == EdgeDeviceKind.Ruler3D)
        .OrderBy(x => x.DeviceKey, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private Calibration3DPreviewSnapshot EmptySnapshot(string deviceKey, string status, string message) => new(
        DeviceKey: deviceKey,
        Status: status,
        Message: message,
        GeneratedAtUtc: DateTime.UtcNow,
        RefreshMode: _options.CurrentValue.Calibration3DPreview.RefreshMode,
        Enabled: _enabled,
        Paused: _paused,
        LineId: null,
        ProfileStartIndex: null,
        ProfileEndIndex: null,
        TargetYStepMm: 0.500m,
        SourceFrameBufferCount: 0,
        SourceSampleCount: 0,
        DecimatedPointCount: 0,
        Bounds: null,
        Points: Array.Empty<RulerProfilePointSample>(),
        PieceCandidates: Array.Empty<RulerPieceCandidate>(),
        RejectedBlobs: Array.Empty<RulerRejectedBlob>(),
        BeltBaseline: _beltBaselines.Get(deviceKey),
        Thresholds: RulerPieceSegmentationService.Thresholds(_options.CurrentValue.Calibration3DPreview.PieceSegmentation),
        EmptyBeltConfidencePct: null,
        SegmentationMode: _options.CurrentValue.Calibration3DPreview.SegmentationMode);

    private static bool IsMetadataTrue(RulerFrameBufferEnvelope frame, string key)
    {
        if (!frame.SdkMetadata.TryGetValue(key, out var value) || value is null) return false;
        return bool.TryParse(value, out var parsed) && parsed;
    }

    private static void AddBoundedSamples(DeviceAccumulation accumulation, IReadOnlyList<RulerProfilePointSample> samples, int maxSamples)
    {
        foreach (var sample in samples)
        {
            if (!sample.IsValid) continue;
            if (accumulation.Samples.Count >= maxSamples) break;
            accumulation.Samples.Add(sample);
        }
    }

    private static IReadOnlyList<RulerProfilePointSample> Decimate(IReadOnlyList<RulerProfilePointSample> samples, int maxPoints)
    {
        if (samples.Count <= maxPoints) return samples.ToArray();
        var step = Math.Max(1, (int)Math.Ceiling(samples.Count / (double)maxPoints));
        return samples.Where((_, index) => index % step == 0).Take(maxPoints).ToArray();
    }

    private static Calibration3DAxisBounds? ComputeBounds(IReadOnlyList<RulerProfilePointSample> points)
    {
        if (points.Count == 0) return null;
        return new Calibration3DAxisBounds(
            MinX: points.Min(x => x.XMm),
            MaxX: points.Max(x => x.XMm),
            MinY: points.Min(x => x.YMm),
            MaxY: points.Max(x => x.YMm),
            MinZ: points.Min(x => x.HeightMm),
            MaxZ: points.Max(x => x.HeightMm));
    }

    private sealed class DeviceAccumulation
    {
        public DeviceAccumulation(long profileStartIndex, DateTime firstSeenUtc)
        {
            ProfileStartIndex = profileStartIndex;
            ProfileEndIndex = profileStartIndex;
            FirstSeenUtc = firstSeenUtc;
            LastSeenUtc = firstSeenUtc;
        }

        public object Lock { get; } = new();
        public List<RulerProfilePointSample> Samples { get; } = new();
        public List<RulerFrameProfileWindow> FrameWindows { get; } = new();
        public long ProfileStartIndex { get; set; }
        public long ProfileEndIndex { get; set; }
        public int FrameBufferCount { get; set; }
        public DateTime FirstSeenUtc { get; }
        public DateTime LastSeenUtc { get; set; }
        public string? LineId { get; set; }
    }
}

public sealed record RulerFrameProfileWindow(long? FrameId, long ProfileStartIndex, long ProfileEndIndex);

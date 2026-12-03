using Bakery.Acquisition.Edge.Configuration;

namespace Bakery.Acquisition.Edge.Contracts;

public enum EdgeDeviceState
{
    Unknown = 0,
    Configured = 1,
    Connecting = 2,
    Running = 3,
    Degraded = 4,
    Faulted = 5,
    Blocked = 6,
    Stopped = 7
}

public enum EdgeServiceState
{
    Unknown = 0,
    Starting = 1,
    Ready = 2,
    Degraded = 3,
    Faulted = 4,
    Stopped = 5
}

public enum EdgeAlarmSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

public sealed record EdgeAlarm(
    string Code,
    EdgeAlarmSeverity Severity,
    string DeviceKey,
    string Message,
    DateTime RaisedAtUtc,
    IReadOnlyDictionary<string, string?> Evidence);

public sealed record EdgeDeadLetterSummary(
    long Count,
    DateTime? LastDeadLetterUtc,
    string? LastReason,
    string? Path);

public sealed record EdgeBlocker(
    string Code,
    string Severity,
    string MissingDependency,
    string ExpectedInterface,
    string TestPlan,
    string FallbackSimulationContract,
    DateTime CreatedAtUtc);

public sealed record NicValidationSnapshot(
    string HostNic,
    bool Found,
    bool? IsUp,
    long? LinkSpeedMbps,
    bool? JumboFramesValidated,
    int? ReceiveBuffers,
    string Status,
    IReadOnlyList<string> Warnings);

public sealed record RawRingBufferSnapshot(
    string RootPath,
    bool Exists,
    long FileCount,
    long TotalBytes,
    long MaxBytes,
    decimal FillPct,
    int TtlHours,
    string Status,
    IReadOnlyList<string> Warnings);

public sealed record EdgeDeviceHealthSnapshot(
    string DeviceKey,
    EdgeDeviceKind Kind,
    EdgeDeviceState State,
    DateTime CheckedAtUtc,
    string Vendor,
    string Model,
    string IpAddress,
    string? MacAddress,
    string? SerialNumber,
    string? FirmwareVersion,
    string HostNic,
    string Protocol,
    string EncoderKey,
    bool IsRealHardwareVerified,
    string? HardwareSourceIdentity,
    long? AcquisitionSequence,
    long? FrameId,
    long ReadFrameBufferCount,
    long ReadProfileCount,
    long ValidProfileCount,
    long InvalidProfileCount,
    long DroppedFrameCount,
    long MissedTriggerCount,
    long ResendPacketCount,
    decimal? ProfileRateHz,
    decimal? EncoderPositionMm,
    decimal? EncoderSpeedMps,
    decimal? BufferFillPct,
    decimal? TemperatureC,
    string? ConfigHash,
    string? CalibrationVersion,
    string StatusMessage,
    IReadOnlyList<string> QualityFlags,
    IReadOnlyList<EdgeBlocker> Blockers,
    NicValidationSnapshot? Nic);

public sealed record EdgeHealthSnapshot(
    string ServiceId,
    EdgeServiceState State,
    DateTime CheckedAtUtc,
    bool ProductionMode,
    bool HardwareRequired,
    bool RejectSimulatorMeasurements,
    int DeviceCount,
    int RunningDeviceCount,
    int BlockedDeviceCount,
    int FaultedDeviceCount,
    long EdgeBacklogCount,
    int EdgeBacklogCapacity,
    EdgeDeadLetterSummary DeadLetters,
    RawRingBufferSnapshot? RawRingBuffer,
    IReadOnlyList<EdgeDeviceHealthSnapshot> Devices,
    IReadOnlyList<EdgeBlocker> Blockers,
    IReadOnlyList<EdgeAlarm> Alarms);

public sealed record RulerFrameBufferEnvelope(
    string DeviceKey,
    long AcquisitionSequence,
    long? FrameId,
    long ProfileStartIndex,
    long ProfileEndIndex,
    int ProfileCount,
    int ValidProfileCount,
    int InvalidProfileCount,
    long? EncoderTicks,
    decimal? EncoderPositionMm,
    long DroppedFrameCount,
    long MissedTriggerCount,
    long ResendPacketCount,
    string? RawCaptureObjectKey,
    DateTime TsUtc,
    IReadOnlyDictionary<string, string?> SdkMetadata)
{
    // Optional decimated samples for admin-only calibration preview. Real SDK adapters populate this only when
    // calibration preview is enabled; production metrics must not depend on it and continuous raw streams are not stored.
    public IReadOnlyList<RulerProfilePointSample> PreviewSamples { get; init; } = Array.Empty<RulerProfilePointSample>();

    // Set by the real Edge piece/window segmenter after a full product-line window has been read.
    public bool IsLineComplete { get; init; }

    public string? LineId { get; init; }
}

public sealed record RulerProfilePointSample(
    long ProfileIndex,
    decimal XMm,
    decimal YMm,
    decimal HeightMm,
    decimal? Reflectance,
    bool IsValid);

public sealed record Calibration3DPreviewControlRequest(string RequestedBy, string Reason, string? DeviceKey);

public sealed record Calibration3DBeltBaselineControlRequest(string RequestedBy, string Reason, string? DeviceKey, int? RequiredSampleCount);

public sealed record Calibration3DPreviewState(
    bool Enabled,
    bool Paused,
    string RefreshMode,
    DateTime? LastCommandAtUtc,
    string? LastCommandBy,
    string? LastCommandReason,
    IReadOnlyList<string> SupportedDeviceKeys,
    IReadOnlyList<Calibration3DBeltBaselineSnapshot> Baselines,
    IReadOnlyList<Calibration3DDevicePreviewSummary> Devices);

public sealed record Calibration3DDevicePreviewSummary(
    string DeviceKey,
    string Status,
    DateTime? LastSnapshotUtc,
    string? LastLineId,
    long? LastProfileStartIndex,
    long? LastProfileEndIndex,
    int PointCount,
    int PieceCandidateCount,
    int RejectedBlobCount,
    decimal? WorstPieceDetailQualityMm,
    decimal? LowestPieceDetailQualityScorePct,
    decimal? EmptyBeltConfidencePct,
    string BeltBaselineStatus,
    string? BeltBaselineVersion,
    string SegmentationMode,
    string Message);

public sealed record Calibration3DPreviewSnapshot(
    string DeviceKey,
    string Status,
    string Message,
    DateTime GeneratedAtUtc,
    string RefreshMode,
    bool Enabled,
    bool Paused,
    string? LineId,
    long? ProfileStartIndex,
    long? ProfileEndIndex,
    decimal TargetYStepMm,
    int SourceFrameBufferCount,
    int SourceSampleCount,
    int DecimatedPointCount,
    Calibration3DAxisBounds? Bounds,
    IReadOnlyList<RulerProfilePointSample> Points,
    IReadOnlyList<RulerPieceCandidate> PieceCandidates,
    IReadOnlyList<RulerRejectedBlob> RejectedBlobs,
    Calibration3DBeltBaselineSnapshot? BeltBaseline,
    Calibration3DSegmentationThresholds Thresholds,
    decimal? EmptyBeltConfidencePct,
    string SegmentationMode);

public sealed record Calibration3DAxisBounds(
    decimal MinX, decimal MaxX,
    decimal MinY, decimal MaxY,
    decimal MinZ, decimal MaxZ);

public sealed record Calibration3DBeltBaselineSnapshot(
    string DeviceKey,
    string Status,
    string? CalibrationVersion,
    DateTime? CapturedAtUtc,
    string? CapturedBy,
    int SampleCount,
    decimal PlaneA,
    decimal PlaneB,
    decimal PlaneC,
    decimal? MinHeightMm,
    decimal? MaxHeightMm,
    decimal? StdDevMm,
    decimal? MaxAbsResidualMm,
    string Quality,
    string Message);

public sealed record Calibration3DSegmentationThresholds(
    decimal MinPieceHeightAboveBeltMm,
    int MaxInactiveGapProfiles,
    decimal XClusterGapMm,
    int MinCandidatePointCount,
    decimal MinCandidateAreaMm2,
    decimal MinCandidateWidthMm,
    decimal MinCandidateLengthMm,
    int MinValidProfileCount,
    decimal EmptyBeltMaxNoiseHeightMm);

public sealed record RulerSegmentationResult(
    IReadOnlyList<RulerPieceCandidate> Candidates,
    IReadOnlyList<RulerRejectedBlob> RejectedBlobs,
    decimal EmptyBeltConfidencePct,
    string SegmentationMode);

public sealed record RulerRejectedBlob(
    string DeviceKey,
    long ProfileStartIndex,
    long ProfileEndIndex,
    decimal MinXmm,
    decimal MaxXmm,
    decimal MinYmm,
    decimal MaxYmm,
    decimal MaxHeightAboveBeltMm,
    int PointCount,
    string Reason);

public sealed record RulerPieceCandidate(
    string PieceLocalId,
    string DeviceKey,
    long ProfileStartIndex,
    long ProfileEndIndex,
    decimal MinXmm,
    decimal MaxXmm,
    decimal MinYmm,
    decimal MaxYmm,
    decimal MaxHeightMm,
    int PointCount,
    int ReadFrameBufferCount,
    int ReadProfileCount,
    decimal RequestedDetailMm,
    decimal? DetailQualityMm,
    decimal DetailQualityScorePct,
    string DetailQualityGrade,
    bool MeetsRequestedDetail,
    string DetectionRule,
    decimal MaxHeightAboveBeltMm,
    decimal WidthMm,
    decimal LengthMm,
    decimal ApproxAreaMm2,
    int ValidProfileCount,
    decimal SegmentationConfidencePct,
    string BeltBaselineStatus,
    string? BeltBaselineVersion);

public sealed record PieceAcquisitionMetricEnvelope(
    Guid RunId,
    string PieceUid,
    int PieceSeqIndex,
    string DeviceKey,
    string? CameraId,
    string? EncoderId,
    decimal? MeasuredLengthMm,
    decimal TargetYStepMm,
    int ReadFrameBufferCount,
    int ReadProfileCount,
    int ExpectedProfileCount,
    int ValidProfileCount,
    int InvalidProfileCount,
    int MissingProfileCount,
    decimal ProfileFidelityPct,
    decimal ActualOverExpectedPct,
    decimal? EffectiveYStepMm,
    string DetailFidelityGrade,
    int DroppedFrameCount,
    int MissedTriggerCount,
    string QualityFlagsJson,
    string IdempotencyKey,
    DateTime TsUtc);

public sealed record InspectorResultEnvelope(
    Guid RunId,
    string PieceUid,
    int PieceSeqIndex,
    long InspectionSequence,
    string DeviceKey,
    string? EncoderId,
    long? EncoderTicks,
    decimal? EncoderPositionMm,
    bool? IsDefect,
    string? DefectType,
    decimal? Confidence,
    string? RuleSetVersion,
    string? LightingProfile,
    string? ImageTokenId,
    DateTime? ImageTokenExpiresAtUtc,
    int ReadFrameBufferCount,
    int ExpectedFrameCount,
    decimal FrameFidelityPct,
    string? RawResultCode,
    string QualityFlagsJson,
    string IdempotencyKey,
    DateTime TsUtc);

public sealed record RawCaptureReferenceEnvelope(
    Guid RunId,
    string PieceUid,
    string DeviceKey,
    string ObjectKey,
    string StorageKind,
    DateTime ExpiresAtUtc,
    string TriggerReason,
    long SizeBytes);

public sealed record EdgeControlRequest(string RequestedBy, string Reason);

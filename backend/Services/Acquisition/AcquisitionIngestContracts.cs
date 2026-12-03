namespace Bakery.Api.Services;

public sealed record IndustrialAcquisitionIngestRequest
{
    public Guid BatchId { get; init; } = Guid.NewGuid();
    public string EdgeNodeId { get; init; } = string.Empty;
    public string? EdgeInstanceId { get; init; }
    public DateTime PublishedAtUtc { get; init; } = DateTime.UtcNow;
    public bool IsSimulator { get; init; }
    public string SourceMode { get; init; } = "REAL_HARDWARE";
    public int? EdgeBacklogCount { get; init; }
    public IReadOnlyList<IndustrialDeviceIngestDto> Devices { get; init; } = Array.Empty<IndustrialDeviceIngestDto>();
    public IReadOnlyList<IndustrialEncoderIngestDto> Encoders { get; init; } = Array.Empty<IndustrialEncoderIngestDto>();
    public IReadOnlyList<CameraConfigurationSnapshotIngestDto> ConfigurationSnapshots { get; init; } = Array.Empty<CameraConfigurationSnapshotIngestDto>();
    public IReadOnlyList<RulerBeltCalibrationSnapshotIngestDto> BeltCalibrationSnapshots { get; init; } = Array.Empty<RulerBeltCalibrationSnapshotIngestDto>();
    public IReadOnlyList<CameraHealthIngestDto> HealthEvents { get; init; } = Array.Empty<CameraHealthIngestDto>();
    public IReadOnlyList<PieceAcquisitionMetricIngestDto> PieceMetrics { get; init; } = Array.Empty<PieceAcquisitionMetricIngestDto>();
    public IReadOnlyList<MeasurementEventIngestDto> Measurements { get; init; } = Array.Empty<MeasurementEventIngestDto>();
    public IReadOnlyList<VisualDefectEventIngestDto> VisualDefects { get; init; } = Array.Empty<VisualDefectEventIngestDto>();
    public IReadOnlyList<EncoderEventIngestDto> EncoderEvents { get; init; } = Array.Empty<EncoderEventIngestDto>();
    public IReadOnlyList<RawCaptureReferenceIngestDto> RawCaptureReferences { get; init; } = Array.Empty<RawCaptureReferenceIngestDto>();
}

public sealed record IndustrialDeviceIngestDto
{
    public string DeviceKey { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public string Vendor { get; init; } = "SICK";
    public string Model { get; init; } = string.Empty;
    public string? SerialNumber { get; init; }
    public string? MacAddress { get; init; }
    public string IpAddress { get; init; } = string.Empty;
    public string? HostNic { get; init; }
    public string Protocol { get; init; } = string.Empty;
    public string? FirmwareVersion { get; init; }
    public string HealthState { get; init; } = "UNKNOWN";
    public bool IsEnabled { get; init; } = true;
    public DateTime? LastSeenUtc { get; init; }
}

public sealed record IndustrialEncoderIngestDto
{
    public string EncoderKey { get; init; } = string.Empty;
    public string DeviceKey { get; init; } = string.Empty;
    public string SignalType { get; init; } = "UNKNOWN";
    public decimal? PulsesPerMm { get; init; }
    public int? PulsesPerRevolution { get; init; }
    public string Direction { get; init; } = "UNKNOWN";
    public long ZeroOffsetTicks { get; init; }
    public decimal? MaxFrequencyHz { get; init; }
    public long? LastTicks { get; init; }
    public decimal? LastPositionMm { get; init; }
    public decimal? LastFrequencyHz { get; init; }
    public string Quality { get; init; } = "UNKNOWN";
    public DateTime? LastSeenUtc { get; init; }
}

public sealed record CameraConfigurationSnapshotIngestDto
{
    public Guid? Id { get; init; }
    public string DeviceKey { get; init; } = string.Empty;
    public string ConfigHash { get; init; } = string.Empty;
    public DateTime AppliedAtUtc { get; init; } = DateTime.UtcNow;
    public string? AppliedBy { get; init; }
    public int? ProfilesPerImage { get; init; }
    public decimal? XStepMm { get; init; }
    public decimal? YStepMm { get; init; }
    public string? PixelFormat { get; init; }
    public int? RectifiedWidthPx { get; init; }
    public string? CalibrationVersion { get; init; }
    public string RoiJson { get; init; } = "{}";
    public string RawGenicamJson { get; init; } = "{}";
}

public sealed record RulerBeltCalibrationSnapshotIngestDto
{
    public Guid? Id { get; init; }
    public string DeviceKey { get; init; } = string.Empty;
    public string CalibrationVersion { get; init; } = string.Empty;
    public DateTime CapturedAtUtc { get; init; } = DateTime.UtcNow;
    public string? CapturedBy { get; init; }
    public int SampleCount { get; init; }
    public decimal PlaneA { get; init; }
    public decimal PlaneB { get; init; }
    public decimal PlaneC { get; init; }
    public decimal? MinHeightMm { get; init; }
    public decimal? MaxHeightMm { get; init; }
    public decimal? StdDevMm { get; init; }
    public decimal? MaxAbsResidualMm { get; init; }
    public string Quality { get; init; } = "UNKNOWN";
    public string ThresholdsJson { get; init; } = "{}";
    public string QualityFlagsJson { get; init; } = "[]";
    public bool IsActive { get; init; } = true;
}

public sealed record CameraHealthIngestDto
{
    public string DeviceKey { get; init; } = string.Empty;
    public DateTime TsUtc { get; init; } = DateTime.UtcNow;
    public string State { get; init; } = "UNKNOWN";
    public int? LinkSpeedMbps { get; init; }
    public decimal? ProfileRateHz { get; init; }
    public decimal? FrameRateHz { get; init; }
    public long DroppedFrameCount { get; init; }
    public long MissedTriggerCount { get; init; }
    public long ResendCount { get; init; }
    public decimal? BufferFillPct { get; init; }
    public decimal? TemperatureC { get; init; }
    public int? EdgeBacklogCount { get; init; }
    public long? LastFrameId { get; init; }
    public long? LastProfileIndex { get; init; }
    public string QualityFlagsJson { get; init; } = "[]";
}

public sealed record PieceAcquisitionMetricIngestDto
{
    public Guid RunId { get; init; }
    public string PieceUid { get; init; } = string.Empty;
    public int PieceSeqIndex { get; init; }
    public string DeviceKey { get; init; } = string.Empty;
    public string? CameraId { get; init; }
    public string? EncoderId { get; init; }
    public decimal? MeasuredLengthMm { get; init; }
    public decimal TargetYStepMm { get; init; } = 0.500m;
    public int ReadFrameBufferCount { get; init; }
    public int ReadProfileCount { get; init; }
    public int ExpectedProfileCount { get; init; }
    public int ValidProfileCount { get; init; }
    public int InvalidProfileCount { get; init; }
    public int MissingProfileCount { get; init; }
    public decimal ProfileFidelityPct { get; init; }
    public decimal ActualOverExpectedPct { get; init; }
    public decimal? EffectiveYStepMm { get; init; }
    public string DetailFidelityGrade { get; init; } = "UNKNOWN";
    public int DroppedFrameCount { get; init; }
    public int MissedTriggerCount { get; init; }
    public long? ProfileStartIndex { get; init; }
    public long? ProfileEndIndex { get; init; }
    public Guid? ConfigSnapshotId { get; init; }
    public Guid? CalibrationSnapshotId { get; init; }
    public string QualityFlagsJson { get; init; } = "[]";
    public DateTime TsUtc { get; init; } = DateTime.UtcNow;
}

public sealed record MeasurementEventIngestDto
{
    public Guid RunId { get; init; }
    public int Point { get; init; }
    public DateTime TsUtc { get; init; } = DateTime.UtcNow;
    public string? CohortId { get; init; }
    public int? RowIndex { get; init; }
    public int? PosInRow { get; init; }
    public int PieceSeqIndex { get; init; }
    public decimal WidthMm { get; init; }
    public decimal LengthMm { get; init; }
    public decimal HeightMm { get; init; }
    public decimal VolumeMm3 { get; init; }
    public decimal EstimatedWeightG { get; init; }
    public decimal? DoughTemperatureC { get; init; }
    public string SourceDeviceId { get; init; } = "edge";
    public string? PieceUid { get; init; }
    public string? CameraId { get; init; }
    public string? DeviceKey { get; init; }
    public string? EncoderId { get; init; }
    public long? EncoderTicks { get; init; }
    public decimal? EncoderPositionMm { get; init; }
    public long? AcquisitionSequence { get; init; }
    public long? FrameId { get; init; }
    public long? ProfileStartIndex { get; init; }
    public long? ProfileEndIndex { get; init; }
    public int ReadFrameBufferCount { get; init; }
    public int ReadProfileCount { get; init; }
    public int ExpectedProfileCount { get; init; }
    public int ValidProfileCount { get; init; }
    public int InvalidProfileCount { get; init; }
    public int MissingProfileCount { get; init; }
    public decimal TargetYStepMm { get; init; } = 0.500m;
    public decimal? EffectiveYStepMm { get; init; }
    public decimal ProfileFidelityPct { get; init; }
    public decimal ActualOverExpectedPct { get; init; }
    public string DetailFidelityGrade { get; init; } = "UNKNOWN";
    public int DroppedFrameCount { get; init; }
    public int MissedTriggerCount { get; init; }
    public string QualityFlagsJson { get; init; } = "[]";
    public Guid? ConfigSnapshotId { get; init; }
    public Guid? CalibrationSnapshotId { get; init; }
}

public sealed record VisualDefectEventIngestDto
{
    public Guid RunId { get; init; }
    public DateTime TsUtc { get; init; } = DateTime.UtcNow;
    public bool IsDefect { get; init; }
    public string DefectType { get; init; } = "UNKNOWN";
    public decimal Confidence { get; init; }
    public string? ImageTokenId { get; init; }
    public string? CohortHintId { get; init; }
    public string? CameraId { get; init; }
    public string? ModelVersion { get; init; }
    public string? LightingProfile { get; init; }
    public int PieceSeqIndex { get; init; }
    public string? DeviceKey { get; init; }
    public string? EncoderId { get; init; }
    public long? EncoderTicks { get; init; }
    public decimal? EncoderPositionMm { get; init; }
    public long? InspectionSequence { get; init; }
    public int ReadFrameBufferCount { get; init; }
    public int ExpectedFrameCount { get; init; } = 1;
    public decimal FrameFidelityPct { get; init; }
    public string? RuleSetVersion { get; init; }
    public string? RawResultCode { get; init; }
    public string QualityFlagsJson { get; init; } = "[]";
}

public sealed record EncoderEventIngestDto
{
    public Guid RunId { get; init; }
    public int SegmentId { get; init; } = 1;
    public DateTime TsUtc { get; init; } = DateTime.UtcNow;
    public string? EncoderId { get; init; }
    public string? DeviceKey { get; init; }
    public long? RawTicks { get; init; }
    public long? DeltaTicks { get; init; }
    public decimal? PositionMm { get; init; }
    public string Direction { get; init; } = "UNKNOWN";
    public decimal? FrequencyHz { get; init; }
    public string Quality { get; init; } = "UNKNOWN";
    public long? Sequence { get; init; }
    public decimal SpeedMps { get; init; }
    public bool IsStopped { get; init; }
}

public sealed record RawCaptureReferenceIngestDto
{
    public Guid RunId { get; init; }
    public string PieceUid { get; init; } = string.Empty;
    public int? PieceSeqIndex { get; init; }
    public string DeviceKey { get; init; } = string.Empty;
    public string ObjectKey { get; init; } = string.Empty;
    public string StorageKind { get; init; } = "EDGE_NVME_RING";
    public DateTime ExpiresAtUtc { get; init; }
    public string TriggerReason { get; init; } = string.Empty;
    public long? SizeBytes { get; init; }
    public string MetadataJson { get; init; } = "{}";
}

public sealed record AcquisitionIngestAcceptedResult(
    bool Accepted,
    Guid BatchId,
    string Message,
    int QueueDepth,
    int QueueCapacity,
    int ItemCount,
    bool Retryable = false);

public sealed record AcquisitionIngestStatusDto(
    int QueueDepth,
    int QueueCapacity,
    long AcceptedBatches,
    long RejectedBatches,
    long WrittenBatches,
    long DeadLetteredBatches,
    DateTime? LastAcceptedUtc,
    DateTime? LastWrittenUtc,
    DateTime? LastDeadLetterUtc,
    string? LastError);

public sealed record AcquisitionIngestWriteResult(
    Guid BatchId,
    int DevicesUpserted,
    int EncodersUpserted,
    int ConfigurationsUpserted,
    int BeltCalibrationsUpserted,
    int HealthEventsWritten,
    int PieceMetricsUpserted,
    int MeasurementsWritten,
    int VisualDefectsWritten,
    int EncoderEventsWritten,
    int RawReferencesUpserted);

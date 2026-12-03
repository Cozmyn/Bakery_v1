namespace Bakery.Acquisition.Edge.Contracts;

public sealed record EdgeIndustrialAcquisitionIngestRequest
{
    public Guid BatchId { get; init; } = Guid.NewGuid();
    public string EdgeNodeId { get; init; } = "Bakery.Acquisition.Edge";
    public string? EdgeInstanceId { get; init; }
    public DateTime PublishedAtUtc { get; init; } = DateTime.UtcNow;
    public bool IsSimulator { get; init; }
    public string SourceMode { get; init; } = "REAL_HARDWARE";
    public int? EdgeBacklogCount { get; init; }
    public IReadOnlyList<EdgeIndustrialDeviceIngestDto> Devices { get; init; } = Array.Empty<EdgeIndustrialDeviceIngestDto>();
    public IReadOnlyList<EdgeIndustrialEncoderIngestDto> Encoders { get; init; } = Array.Empty<EdgeIndustrialEncoderIngestDto>();
    public IReadOnlyList<EdgeRulerBeltCalibrationSnapshotIngestDto> BeltCalibrationSnapshots { get; init; } = Array.Empty<EdgeRulerBeltCalibrationSnapshotIngestDto>();
    public IReadOnlyList<EdgeCameraHealthIngestDto> HealthEvents { get; init; } = Array.Empty<EdgeCameraHealthIngestDto>();
    public IReadOnlyList<EdgeRawCaptureReferenceIngestDto> RawCaptureReferences { get; init; } = Array.Empty<EdgeRawCaptureReferenceIngestDto>();
}

public sealed record EdgeIndustrialDeviceIngestDto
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

public sealed record EdgeIndustrialEncoderIngestDto
{
    public string EncoderKey { get; init; } = string.Empty;
    public string DeviceKey { get; init; } = string.Empty;
    public string SignalType { get; init; } = "UNKNOWN";
    public decimal? LastPositionMm { get; init; }
    public decimal? LastFrequencyHz { get; init; }
    public string Quality { get; init; } = "UNKNOWN";
    public DateTime? LastSeenUtc { get; init; }
}

public sealed record EdgeRulerBeltCalibrationSnapshotIngestDto
{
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
    public bool IsActive { get; init; }
}

public sealed record EdgeCameraHealthIngestDto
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

public sealed record EdgeRawCaptureReferenceIngestDto
{
    public Guid RunId { get; init; }
    public string PieceUid { get; init; } = string.Empty;
    public string DeviceKey { get; init; } = string.Empty;
    public string ObjectKey { get; init; } = string.Empty;
    public string StorageKind { get; init; } = "EDGE_NVME_RING";
    public DateTime ExpiresAtUtc { get; init; }
    public string TriggerReason { get; init; } = string.Empty;
    public long? SizeBytes { get; init; }
    public string MetadataJson { get; init; } = "{}";
}

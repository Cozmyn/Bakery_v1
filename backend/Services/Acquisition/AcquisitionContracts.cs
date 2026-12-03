namespace Bakery.Api.Services;

/// <summary>
/// Identifies the physical or simulated source of operational events entering the bakery platform.
/// Phase 5 intentionally registers only the simulator implementation; real industrial SDK adapters must be
/// implemented and validated with the vendor SDK and hardware before being enabled in production.
/// </summary>
public enum AcquisitionSourceKind
{
    Unknown = 0,
    Simulator = 1,
    SickRuler3120 = 2,
    GenICam = 3,
    SickRuler3000 = 8,
    SickInspector83x = 9,
    IndustrialEdge = 10,
    Plc = 4,
    PackagingCounter = 5,
    Scale = 6,
    OperatorInput = 7
}

public enum AcquisitionSourceState
{
    Unknown = 0,
    Stopped = 1,
    Starting = 2,
    Running = 3,
    Degraded = 4,
    Stopping = 5,
    Faulted = 6,
    NotImplemented = 7
}

public sealed record AcquisitionSourceDescriptor(
    string SourceId,
    string DisplayName,
    AcquisitionSourceKind Kind,
    bool IsSimulator,
    bool IsImplemented,
    IReadOnlyList<string> Capabilities,
    string? ImplementationNotes = null);

public sealed record AcquisitionSourceHealth(
    string SourceId,
    AcquisitionSourceState State,
    DateTime CheckedAtUtc,
    DateTime? LastEventUtc,
    long? LastSequence,
    long DroppedFrameCount,
    int? BufferedItemCount,
    int? BufferCapacity,
    string StatusMessage,
    IReadOnlyDictionary<string, string>? Details = null,
    string? DeviceKey = null,
    bool IsRealHardware = false,
    string? HardwareSourceIdentity = null,
    long MissedTriggerCount = 0,
    long ReadFrameBufferCount = 0,
    long ReadProfileCount = 0,
    long ValidProfileCount = 0,
    decimal? ProfileRateHz = null,
    decimal? EncoderPositionMm = null,
    decimal? EncoderSpeedMps = null,
    decimal? LastPieceFidelityPct = null,
    string? LastDetailFidelityGrade = null);

public sealed record AcquisitionStartRequest(Guid ProductId, string StartedBy);

public sealed record AcquisitionStartResult(bool Ok, string Message, Guid? RunId);

public sealed record AcquisitionStopResult(bool Ok, string Message);

public interface IAcquisitionSource
{
    AcquisitionSourceDescriptor Descriptor { get; }

    AcquisitionSourceHealth GetHealth();

    Task<AcquisitionStartResult> StartAsync(AcquisitionStartRequest request, CancellationToken cancellationToken = default);

    Task<AcquisitionStopResult> StopAsync(string stoppedBy, CancellationToken cancellationToken = default);
}

public sealed class AcquisitionOptions
{
    public string ActiveSourceId { get; set; } = SimulatorAcquisitionSource.SourceId;

    /// <summary>
    /// When false, the API can be ready while the acquisition source is stopped intentionally.
    /// Production deployments can set this to true only when operations require a source to be running.
    /// </summary>
    public bool RequireRunningForReadiness { get; set; } = false;

    public int StaleAfterSeconds { get; set; } = 30;

    public int SimulatorBufferCapacity { get; set; } = 1000;
}

public static class AcquisitionCapabilities
{
    public const string Measurements = "measurements";
    public const string VisionDefects = "vision-defects";
    public const string EncoderTelemetry = "encoder-telemetry";
    public const string ProcessTelemetry = "process-telemetry";
    public const string PackagingLoad = "packaging-load";
    public const string PackagingWeight = "packaging-weight";
    public const string Health = "health";
    public const string SequenceTracking = "sequence-tracking";
    public const string DroppedFrameDetection = "dropped-frame-detection";
    public const string BoundedBuffering = "bounded-buffering";
    public const string IndustrialHardwareIdentity = "industrial-hardware-identity";
    public const string ProfileFidelity = "profile-fidelity";
    public const string CameraHealthEvents = "camera-health-events";
    public const string RawCaptureReferences = "raw-capture-references";
    public const string EdgeBackpressure = "edge-backpressure";
}

public sealed record IndustrialDeviceSnapshot(
    string DeviceKey,
    string Role,
    string Vendor,
    string Model,
    string? SerialNumber,
    string? MacAddress,
    string IpAddress,
    string? HostNic,
    string Protocol,
    string HealthState,
    bool IsEnabled,
    DateTime? LastSeenUtc,
    string? FirmwareVersion,
    string? ConfigHash,
    AcquisitionSourceState SourceState,
    bool IsRealHardware,
    long ReadFrameBufferCount,
    long ReadProfileCount,
    long ValidProfileCount,
    long DroppedFrameCount,
    long MissedTriggerCount,
    decimal? ProfileRateHz,
    decimal? LastPieceFidelityPct,
    string? DetailFidelityGrade);

public sealed record IndustrialEncoderSnapshot(
    string EncoderKey,
    string DeviceKey,
    string SignalType,
    decimal? PulsesPerMm,
    decimal? MaxFrequencyHz,
    long? LastTicks,
    decimal? LastPositionMm,
    decimal? FrequencyHz,
    string Direction,
    string Quality,
    DateTime? LastSeenUtc);

public sealed record PieceAcquisitionMetricDto(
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
    DateTime TsUtc);

public sealed record AcquisitionFidelitySummaryDto(
    Guid RunId,
    int PieceCount,
    decimal? AverageProfileFidelityPct,
    decimal? MinimumProfileFidelityPct,
    int LowFidelityPieceCount,
    int DroppedFramePieceCount,
    int MissedTriggerPieceCount,
    DateTime? FromUtc,
    DateTime? ToUtc);

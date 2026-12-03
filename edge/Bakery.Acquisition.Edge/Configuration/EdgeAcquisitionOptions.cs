namespace Bakery.Acquisition.Edge.Configuration;

public sealed class EdgeAcquisitionOptions
{
    public bool ProductionMode { get; set; } = true;

    public bool HardwareRequired { get; set; } = true;

    public bool RejectSimulatorMeasurements { get; set; } = true;

    public int HealthPublishIntervalMs { get; set; } = 1000;

    public string ControlHeaderName { get; set; } = "X-Edge-Control-Role";

    public string RequiredControlRole { get; set; } = "AcquisitionEngineer";

    public BackendPublisherOptions Backend { get; set; } = new();

    public RawRingBufferOptions RawRingBuffer { get; set; } = new();

    public SickSdkOptions SickSdk { get; set; } = new();

    public EdgeStabilityOptions Stability { get; set; } = new();

    public Calibration3DPreviewOptions Calibration3DPreview { get; set; } = new();

    public List<EdgeDeviceOptions> Devices { get; set; } = DefaultDevices().ToList();

    public IEnumerable<EdgeDeviceOptions> EnabledDevices() => Devices.Where(x => x.IsEnabled);

    public static IReadOnlyList<EdgeDeviceOptions> DefaultDevices() => new[]
    {
        EdgeDeviceOptions.Ruler("P1_RULER", "ENC_P1", "192.168.10.10", "NIC_P1"),
        EdgeDeviceOptions.Ruler("P2_RULER", "ENC_P2", "192.168.20.10", "NIC_P2"),
        EdgeDeviceOptions.Ruler("P3_RULER", "ENC_P3", "192.168.30.10", "NIC_P3"),
        new EdgeDeviceOptions
        {
            DeviceKey = "VIS_INSPECTOR",
            Kind = EdgeDeviceKind.Inspector2D,
            Vendor = "SICK",
            Model = "Inspector83x",
            IpAddress = "192.168.40.10",
            HostNic = "NIC_VIS",
            Protocol = "SICK AppSpace/fieldbus/result output",
            EncoderKey = "ENC_VIS"
        }
    };
}

public sealed class EdgeDeviceOptions
{
    public string DeviceKey { get; set; } = string.Empty;

    public EdgeDeviceKind Kind { get; set; } = EdgeDeviceKind.Unknown;

    public string Vendor { get; set; } = "SICK";

    public string Model { get; set; } = string.Empty;

    public string IpAddress { get; set; } = string.Empty;

    public string? MacAddress { get; set; }

    public string HostNic { get; set; } = string.Empty;

    public string Protocol { get; set; } = string.Empty;

    public string EncoderKey { get; set; } = string.Empty;

    public int? ProfilesPerImage { get; set; } = 600;

    public decimal? TargetYStepMm { get; set; } = 0.500m;

    public int? RectifiedWidthPx { get; set; } = 2400;

    public string? RangePixelFormat { get; set; } = "Coord3D_C12p";

    public bool ReflectanceEnabled { get; set; } = false;

    public int? ExpectedProfileRateHz { get; set; } = 6000;

    public bool IsEnabled { get; set; } = true;

    public static EdgeDeviceOptions Ruler(string deviceKey, string encoderKey, string ipAddress, string hostNic) => new()
    {
        DeviceKey = deviceKey,
        Kind = EdgeDeviceKind.Ruler3D,
        Vendor = "SICK",
        Model = "Ruler3120/Ruler3000",
        IpAddress = ipAddress,
        HostNic = hostNic,
        Protocol = "GigE Vision/GenICam/GenIStream",
        EncoderKey = encoderKey,
        ProfilesPerImage = 600,
        TargetYStepMm = 0.500m,
        RectifiedWidthPx = 2400,
        RangePixelFormat = "Coord3D_C12p",
        ReflectanceEnabled = false,
        ExpectedProfileRateHz = 6000
    };
}

public sealed class BackendPublisherOptions
{
    public bool Enabled { get; set; } = false;

    public string Endpoint { get; set; } = "https://localhost:5001/api/acquisition/edge";

    public string Transport { get; set; } = "https-mtls";

    public int TimeoutSeconds { get; set; } = 5;

    public int MaxRetryAttempts { get; set; } = 3;

    public int BoundedQueueCapacity { get; set; } = 10000;

    public string ApiKeyHeaderName { get; set; } = "X-Edge-Ingest-Key";

    public string ApiKey { get; set; } = string.Empty;

    public int CircuitBreakerFailureThreshold { get; set; } = 5;

    public int CircuitBreakerOpenSeconds { get; set; } = 30;
}

public sealed class RawRingBufferOptions
{
    public string RootPath { get; set; } = @"D:\BakeryAcquisition\RawRingBuffer";

    public int TtlHours { get; set; } = 24;

    public long MaxBytes { get; set; } = 500L * 1024L * 1024L * 1024L;

    public string ObjectKeyPrefix { get; set; } = "bakery-edge";
}

public sealed class SickSdkOptions
{
    public bool Required { get; set; } = true;

    public string ExpectedRuntimeHint { get; set; } = "Install SICK 3D Stream SDK, Stream Setup and GenTL producer components on the Edge PC.";

    public string? GenIStreamAssemblyPath { get; set; }
}

public enum EdgeDeviceKind
{
    Unknown = 0,
    Ruler3D = 1,
    Inspector2D = 2
}


public sealed class EdgeStabilityOptions
{
    public int DeviceStaleSeconds { get; set; } = 3;

    public int NoProfilesWhileEncoderMovingSeconds { get; set; } = 1;

    public decimal EncoderMovingThresholdMps { get; set; } = 0.05m;

    public decimal WarningFidelityPct { get; set; } = 95.0m;

    public decimal CriticalFidelityPct { get; set; } = 90.0m;

    public int BacklogHighSeconds { get; set; } = 2;

    public decimal BacklogHighFillPct { get; set; } = 0.75m;

    public int MaxConsecutiveReadFailuresBeforeFault { get; set; } = 3;

    public int ReconnectInitialDelayMs { get; set; } = 500;

    public int ReconnectMaxDelayMs { get; set; } = 10000;

    public bool DeadLetterFailedBackendPublishes { get; set; } = true;

    public int DeadLetterRetentionDays { get; set; } = 14;

    public string DeadLetterDirectoryName { get; set; } = "_deadletter";

    public decimal RawRingBufferHighFillPct { get; set; } = 0.85m;

    public decimal RawRingBufferCriticalFillPct { get; set; } = 0.95m;
}


public sealed class Calibration3DPreviewOptions
{
    public bool EnabledOnStartup { get; set; } = false;

    public int MaxPointsPerDeviceSnapshot { get; set; } = 8000;

    public int MaxSamplesPerLine { get; set; } = 30000;

    public int AutoCompleteAfterProfiles { get; set; } = 0;

    public string RefreshMode { get; set; } = "ON_FULL_LINE_COMPLETE";

    public string SegmentationMode { get; set; } = "CALIBRATED_CONNECTED_COMPONENTS";

    public bool RequireBeltBaselineForPieceDetection { get; set; } = true;

    public int BeltBaselineMinimumSamples { get; set; } = 500;

    public decimal BeltBaselineMaxStdDevMm { get; set; } = 1.500m;

    public RulerPieceSegmentationOptions PieceSegmentation { get; set; } = new();
}

public sealed class RulerPieceSegmentationOptions
{
    // Compatibility alias. Market Phase 2 uses calibrated height-above-belt; legacy absolute-Z checks remain fallback only.
    public decimal MinPieceHeightMm { get; set; } = 10.0m;

    public decimal MinPieceHeightAboveBeltMm { get; set; } = 10.0m;

    public int MaxInactiveGapProfiles { get; set; } = 4;

    public decimal XClusterGapMm { get; set; } = 30.0m;

    public int MinCandidatePointCount { get; set; } = 8;

    public decimal MinCandidateAreaMm2 { get; set; } = 250.0m;

    public decimal MinCandidateWidthMm { get; set; } = 10.0m;

    public decimal MinCandidateLengthMm { get; set; } = 10.0m;

    public int MinValidProfileCount { get; set; } = 3;

    public decimal GridCellXmm { get; set; } = 10.0m;

    public decimal GridCellYmm { get; set; } = 10.0m;

    public decimal EmptyBeltMaxNoiseHeightMm { get; set; } = 3.0m;

    public decimal ClosePieceValleyHeightMm { get; set; } = 4.0m;
}

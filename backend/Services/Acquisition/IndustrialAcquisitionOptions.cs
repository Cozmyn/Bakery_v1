namespace Bakery.Api.Services;

public sealed class IndustrialAcquisitionOptions
{
    public bool ProductionMode { get; set; } = false;

    public bool AllowSimulatorInProduction { get; set; } = false;

    public string EdgeEndpoint { get; set; } = "https://localhost:7443";

    public string Transport { get; set; } = "https-mtls";

    public string EdgeControlHeaderName { get; set; } = "X-Edge-Control-Role";

    public string EdgeControlHeaderValue { get; set; } = "AcquisitionEngineer";

    public int EdgeRequestTimeoutSeconds { get; set; } = 5;

    public int IngestBatchSize { get; set; } = 250;

    public int IngestQueueCapacity { get; set; } = 10000;

    public int DeadLetterRetentionDays { get; set; } = 14;

    public decimal TargetYStepMm { get; set; } = 0.500m;

    public decimal ValidProfileRatioThreshold { get; set; } = 0.80m;

    public decimal WarningFidelityPct { get; set; } = 95.00m;

    public decimal CriticalFidelityPct { get; set; } = 90.00m;

    public int RawCaptureTtlHours { get; set; } = 24;

    public bool RequireRealHardwareForReadiness { get; set; } = false;

    public List<IndustrialDeviceOption> Devices { get; set; } = IndustrialDeviceOption.DefaultDevices.ToList();

    public List<IndustrialEncoderOption> Encoders { get; set; } = IndustrialEncoderOption.DefaultEncoders.ToList();
}

public sealed class IndustrialDeviceOption
{
    public string DeviceKey { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Vendor { get; set; } = "SICK";
    public string Model { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string HostNic { get; set; } = string.Empty;
    public string Protocol { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;

    public static readonly IReadOnlyList<IndustrialDeviceOption> DefaultDevices = new[]
    {
        new IndustrialDeviceOption { DeviceKey = IndustrialDeviceKeys.P1Ruler, Role = "RULER_3D", Model = "Ruler3120/Ruler3000", IpAddress = "192.168.10.10", HostNic = "NIC_P1", Protocol = "GigE Vision/GenICam/GenIStream" },
        new IndustrialDeviceOption { DeviceKey = IndustrialDeviceKeys.P2Ruler, Role = "RULER_3D", Model = "Ruler3120/Ruler3000", IpAddress = "192.168.20.10", HostNic = "NIC_P2", Protocol = "GigE Vision/GenICam/GenIStream" },
        new IndustrialDeviceOption { DeviceKey = IndustrialDeviceKeys.P3Ruler, Role = "RULER_3D", Model = "Ruler3120/Ruler3000", IpAddress = "192.168.30.10", HostNic = "NIC_P3", Protocol = "GigE Vision/GenICam/GenIStream" },
        new IndustrialDeviceOption { DeviceKey = IndustrialDeviceKeys.VisInspector, Role = "VIS_2D_INSPECTION", Model = "Inspector83x", IpAddress = "192.168.40.10", HostNic = "NIC_VIS", Protocol = "SICK AppSpace/fieldbus/result output" }
    };
}

public sealed class IndustrialEncoderOption
{
    public string EncoderKey { get; set; } = string.Empty;
    public string DeviceKey { get; set; } = string.Empty;
    public string SignalType { get; set; } = "UNKNOWN";
    public decimal? PulsesPerMm { get; set; }
    public decimal? MaxFrequencyHz { get; set; }

    public static readonly IReadOnlyList<IndustrialEncoderOption> DefaultEncoders = new[]
    {
        new IndustrialEncoderOption { EncoderKey = "ENC_P1", DeviceKey = IndustrialDeviceKeys.P1Ruler, SignalType = "RS422_QUADRATURE" },
        new IndustrialEncoderOption { EncoderKey = "ENC_P2", DeviceKey = IndustrialDeviceKeys.P2Ruler, SignalType = "RS422_QUADRATURE" },
        new IndustrialEncoderOption { EncoderKey = "ENC_P3", DeviceKey = IndustrialDeviceKeys.P3Ruler, SignalType = "RS422_QUADRATURE" },
        new IndustrialEncoderOption { EncoderKey = "ENC_VIS", DeviceKey = IndustrialDeviceKeys.VisInspector, SignalType = "INSPECTOR_TRIGGER_ENCODER" }
    };
}

public static class IndustrialDeviceKeys
{
    public const string P1Ruler = "P1_RULER";
    public const string P2Ruler = "P2_RULER";
    public const string P3Ruler = "P3_RULER";
    public const string VisInspector = "VIS_INSPECTOR";

    public static readonly IReadOnlySet<string> Rulers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        P1Ruler,
        P2Ruler,
        P3Ruler
    };

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        P1Ruler,
        P2Ruler,
        P3Ruler,
        VisInspector
    };
}

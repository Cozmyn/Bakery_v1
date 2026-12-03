using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Infrastructure;
using Microsoft.Extensions.Options;

namespace Bakery.Acquisition.Edge.Services;

/// <summary>
/// Market-readiness validator for the camera-side Edge host. This intentionally checks deployability
/// gates that are not covered by liveness/readiness: host NIC evidence, SDK dependency declarations,
/// raw ring buffer safety, per-camera baseline state and fail-closed production configuration.
/// </summary>
public sealed class EdgeMarketReadinessService
{
    private readonly EdgeHealthState _health;
    private readonly IRulerBeltBaselineStore _baselines;
    private readonly IRawRingBufferStore _rawRing;
    private readonly INicValidator _nicValidator;
    private readonly IOptionsMonitor<EdgeAcquisitionOptions> _options;

    public EdgeMarketReadinessService(
        EdgeHealthState health,
        IRulerBeltBaselineStore baselines,
        IRawRingBufferStore rawRing,
        INicValidator nicValidator,
        IOptionsMonitor<EdgeAcquisitionOptions> options)
    {
        _health = health;
        _baselines = baselines;
        _rawRing = rawRing;
        _nicValidator = nicValidator;
        _options = options;
    }

    public EdgeMarketReadinessSnapshot Evaluate()
    {
        var now = DateTime.UtcNow;
        var opts = _options.CurrentValue;
        var health = _health.Snapshot();
        var devices = opts.EnabledDevices().ToArray();
        var rulers = devices.Where(x => x.Kind == EdgeDeviceKind.Ruler3D).ToArray();
        var baselines = _baselines.GetAll();
        var rawRing = _rawRing.Snapshot();
        var gates = new List<EdgeMarketReadinessGate>();

        gates.Add(Gate(
            "EDGE_PRODUCTION_FAIL_CLOSED",
            opts.ProductionMode && opts.HardwareRequired && opts.RejectSimulatorMeasurements,
            opts.ProductionMode && opts.HardwareRequired && opts.RejectSimulatorMeasurements ? "Production fail-closed mode is enabled." : "Enable ProductionMode, HardwareRequired and RejectSimulatorMeasurements for market deployment."));

        gates.Add(Gate(
            "SICK_SDK_DECLARED_REQUIRED",
            opts.SickSdk.Required,
            opts.SickSdk.Required ? opts.SickSdk.ExpectedRuntimeHint : "SICK SDK is not marked required; market deployment must require vendor SDK/GenTL evidence."));

        gates.Add(Gate(
            "ALL_FOUR_DEVICES_CONFIGURED",
            devices.Length == 4 && devices.Select(x => x.DeviceKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4,
            $"Configured enabled device count is {devices.Length}; expected exactly P1_RULER, P2_RULER, P3_RULER and VIS_INSPECTOR."));

        var nicSnapshots = devices.Select(x => _nicValidator.Validate(x.HostNic)).ToArray();
        var isolatedNicCount = devices.Select(x => x.HostNic).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        gates.Add(Gate(
            "ISOLATED_NICS_DECLARED",
            isolatedNicCount >= devices.Length,
            isolatedNicCount >= devices.Length ? "Every acquisition point has a distinct declared HostNic." : $"Only {isolatedNicCount} distinct HostNic values are declared for {devices.Length} devices."));

        gates.Add(Gate(
            "NIC_LINK_AND_TUNING_EVIDENCE",
            nicSnapshots.All(x => x.Found && x.IsUp == true && x.LinkSpeedMbps.HasValue && x.LinkSpeedMbps.Value >= 1000 && x.Warnings.Count == 0),
            "NICs must be present/up at >=1Gbps with validated jumbo frames and receive buffers. Portable .NET cannot prove driver-level tuning; use scripts/windows/validate_edge_hardware.ps1 on the Edge PC."));

        var activeBaselineCount = baselines.Count(x => rulers.Any(r => string.Equals(r.DeviceKey, x.DeviceKey, StringComparison.OrdinalIgnoreCase)) && string.Equals(x.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase));
        gates.Add(Gate(
            "ACTIVE_BELT_BASELINES",
            activeBaselineCount == rulers.Length && rulers.Length == 3,
            $"{activeBaselineCount}/{rulers.Length} Ruler devices have ACTIVE empty-belt baseline snapshots."));

        gates.Add(Gate(
            "RAW_RING_BUFFER_READY",
            rawRing.Exists && rawRing.MaxBytes >= 100L * 1024L * 1024L * 1024L && rawRing.FillPct < 85m,
            rawRing.Exists ? $"Raw ring buffer fill is {rawRing.FillPct:0.##}% of {rawRing.MaxBytes} bytes." : "Raw ring buffer root does not exist."));

        gates.Add(Gate(
            "EDGE_BACKEND_PUBLISHER_CONFIGURED",
            opts.Backend.Enabled && !string.IsNullOrWhiteSpace(opts.Backend.Endpoint) && !string.IsNullOrWhiteSpace(opts.Backend.ApiKey),
            opts.Backend.Enabled ? "Backend publisher is enabled with endpoint and API key configured." : "Backend publisher is disabled or missing endpoint/API key."));

        gates.Add(Gate(
            "NO_ACTIVE_EDGE_BLOCKERS",
            health.Blockers.Count == 0 && health.Alarms.All(a => a.Severity != EdgeAlarmSeverity.Critical),
            $"Edge reports {health.Blockers.Count} blocker(s) and {health.Alarms.Count(a => a.Severity == EdgeAlarmSeverity.Critical)} critical alarm(s)."));

        var status = gates.Any(x => x.Status == "BLOCKED") ? "BLOCKED" : gates.Any(x => x.Status == "WARNING") ? "WARNING" : "MARKET_EDGE_READY";

        return new EdgeMarketReadinessSnapshot(
            now,
            status,
            health.ServiceId,
            opts.ProductionMode,
            opts.HardwareRequired,
            opts.RejectSimulatorMeasurements,
            devices.Select(x => new EdgeMarketDeviceConfig(x.DeviceKey, x.Kind.ToString(), x.IpAddress, x.HostNic, x.Protocol, x.EncoderKey, x.ExpectedProfileRateHz, x.ProfilesPerImage, x.RectifiedWidthPx, x.ReflectanceEnabled)).ToArray(),
            nicSnapshots,
            baselines,
            rawRing,
            gates);
    }

    private static EdgeMarketReadinessGate Gate(string key, bool pass, string message, string severity = "BLOCKED") =>
        new(key, pass ? "PASS" : severity, message);
}

public sealed record EdgeMarketReadinessSnapshot(
    DateTime EvaluatedAtUtc,
    string Status,
    string ServiceId,
    bool ProductionMode,
    bool HardwareRequired,
    bool RejectSimulatorMeasurements,
    IReadOnlyList<EdgeMarketDeviceConfig> Devices,
    IReadOnlyList<NicValidationSnapshot> NicValidation,
    IReadOnlyList<Calibration3DBeltBaselineSnapshot> BeltBaselines,
    RawRingBufferSnapshot RawRingBuffer,
    IReadOnlyList<EdgeMarketReadinessGate> Gates);

public sealed record EdgeMarketDeviceConfig(
    string DeviceKey,
    string Kind,
    string IpAddress,
    string HostNic,
    string Protocol,
    string EncoderKey,
    int? ExpectedProfileRateHz,
    int? ProfilesPerImage,
    int? RectifiedWidthPx,
    bool ReflectanceEnabled);

public sealed record EdgeMarketReadinessGate(string Key, string Status, string Message);

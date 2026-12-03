using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;

namespace Bakery.Acquisition.Edge.Adapters;

public interface ISickGenIStreamApi
{
    bool IsAvailable { get; }

    string RuntimeDescription { get; }

    Task<SickDeviceDiscoveryResult> DiscoverAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task OpenAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task ApplyConfigurationAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task StartAcquisitionAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task StopAcquisitionAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    IAsyncEnumerable<RulerFrameBufferEnvelope> ReadFrameBuffersAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);
}

public sealed record SickDeviceDiscoveryResult(
    bool Found,
    string? HardwareSourceIdentity,
    string? SerialNumber,
    string? MacAddress,
    string? FirmwareVersion,
    IReadOnlyDictionary<string, string?> RawGenICamMetadata,
    EdgeBlocker? Blocker);

public sealed class MissingSickGenIStreamApi : ISickGenIStreamApi
{
    public bool IsAvailable => false;

    public string RuntimeDescription => "SICK 3D Stream SDK / GenIStream runtime is not bound in this Phase 2 sandbox build.";

    public Task<SickDeviceDiscoveryResult> DiscoverAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        return Task.FromResult(new SickDeviceDiscoveryResult(
            Found: false,
            HardwareSourceIdentity: null,
            SerialNumber: null,
            MacAddress: null,
            FirmwareVersion: null,
            RawGenICamMetadata: new Dictionary<string, string?>
            {
                ["deviceKey"] = device.DeviceKey,
                ["expectedProtocol"] = device.Protocol,
                ["expectedIp"] = device.IpAddress,
                ["sdkRuntime"] = RuntimeDescription
            },
            Blocker: SickSdkBlocker(device)));
    }

    public Task OpenAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) =>
        throw new HardwareDependencyMissingException(SickSdkBlocker(device));

    public Task ApplyConfigurationAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) =>
        throw new HardwareDependencyMissingException(SickSdkBlocker(device));

    public Task StartAcquisitionAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) =>
        throw new HardwareDependencyMissingException(SickSdkBlocker(device));

    public Task StopAcquisitionAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) => Task.CompletedTask;

    public async IAsyncEnumerable<RulerFrameBufferEnvelope> ReadFrameBuffersAsync(EdgeDeviceOptions device, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        throw new HardwareDependencyMissingException(SickSdkBlocker(device));
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    public static EdgeBlocker SickSdkBlocker(EdgeDeviceOptions device) => new(
        Code: "SICK_GENISTREAM_SDK_MISSING",
        Severity: "BLOCKER",
        MissingDependency: "SICK 3D Stream SDK / GenIStream / GenTL runtime and validated Ruler camera access",
        ExpectedInterface: $"ISickGenIStreamApi must discover {device.DeviceKey} by IP/MAC, open the GenICam device, apply ProfilesPerImage={device.ProfilesPerImage}, RectifiedWidthPx={device.RectifiedWidthPx}, RangePixelFormat={device.RangePixelFormat}, ReflectanceEnabled={device.ReflectanceEnabled}, start encoder-triggered acquisition, and return SDK frame buffers with profile indices, encoder metadata, dropped/resend/missed-trigger counters.",
        TestPlan: "Install SICK Stream Setup and 3D Stream SDK on the Edge PC, verify vendor tool discovery on the isolated NIC, capture 30 minutes at the target ROI and 6000 profiles/s without dropped frames, then run the hardware-in-the-loop Ruler adapter contract tests.",
        FallbackSimulationContract: "Simulation may be used only in non-production test mode and must be labeled simulator. ProductionMode must publish BLOCKED/FAULTED health and must not emit simulator measurements as real hardware.",
        CreatedAtUtc: DateTime.UtcNow);
}

using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Infrastructure;
using Bakery.Acquisition.Edge.Services;

namespace Bakery.Acquisition.Edge.Adapters;

public interface ISickRulerCameraClient
{
    Task<EdgeDeviceHealthSnapshot> ProbeAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task StartAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task StopAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    IAsyncEnumerable<RulerFrameBufferEnvelope> ReadFrameBuffersAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);
}

public sealed class SickRulerCameraClient : ISickRulerCameraClient
{
    private readonly ISickGenIStreamApi _sdk;
    private readonly INicValidator _nicValidator;
    private readonly ILogger<SickRulerCameraClient> _logger;

    public SickRulerCameraClient(
        ISickGenIStreamApi sdk,
        INicValidator nicValidator,
        ILogger<SickRulerCameraClient> logger)
    {
        _sdk = sdk;
        _nicValidator = nicValidator;
        _logger = logger;
    }

    public async Task<EdgeDeviceHealthSnapshot> ProbeAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        var nic = _nicValidator.Validate(device.HostNic);
        var discovery = await _sdk.DiscoverAsync(device, cancellationToken);
        var blockers = new List<EdgeBlocker>();
        if (discovery.Blocker is not null) blockers.Add(discovery.Blocker);
        blockers.AddRange(nic.Warnings.Select(w => new EdgeBlocker(
            Code: "NIC_VALIDATION_WARNING",
            Severity: "WARNING",
            MissingDependency: w,
            ExpectedInterface: "Edge PC must expose one validated private NIC/subnet per camera with jumbo frames and receive buffers validated before pilot.",
            TestPlan: "Run the platform NIC validation checklist on the industrial Edge PC, record link speed, jumbo frame packet test, receive-buffer setting and firewall isolation evidence.",
            FallbackSimulationContract: "NIC validation cannot be simulated as real hardware. Leave affected device degraded/blocked in ProductionMode.",
            CreatedAtUtc: DateTime.UtcNow)));

        var state = discovery.Found && _sdk.IsAvailable && nic.Found
            ? EdgeDeviceState.Configured
            : EdgeDeviceState.Blocked;

        var status = discovery.Found
            ? $"{device.DeviceKey} discovered through SICK GenIStream. Acquisition has not started."
            : $"{device.DeviceKey} is blocked until SICK GenIStream discovery succeeds on {device.HostNic}/{device.IpAddress}.";

        if (!_sdk.IsAvailable)
        {
            _logger.LogWarning("Ruler device {DeviceKey} blocked because SICK GenIStream SDK is unavailable. Expected runtime: {RuntimeDescription}", device.DeviceKey, _sdk.RuntimeDescription);
        }

        return EdgeHealthFactory.FromOptions(
            device,
            state,
            status,
            isRealHardwareVerified: discovery.Found && _sdk.IsAvailable,
            hardwareSourceIdentity: discovery.HardwareSourceIdentity,
            serialNumber: discovery.SerialNumber,
            macAddress: discovery.MacAddress ?? device.MacAddress,
            firmwareVersion: discovery.FirmwareVersion,
            blockers: blockers,
            nic: nic);
    }

    public async Task StartAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        if (!_sdk.IsAvailable)
        {
            throw new HardwareDependencyMissingException(MissingSickGenIStreamApi.SickSdkBlocker(device));
        }

        await _sdk.OpenAsync(device, cancellationToken);
        await _sdk.ApplyConfigurationAsync(device, cancellationToken);
        await _sdk.StartAcquisitionAsync(device, cancellationToken);
    }

    public Task StopAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) =>
        _sdk.StopAcquisitionAsync(device, cancellationToken);

    public IAsyncEnumerable<RulerFrameBufferEnvelope> ReadFrameBuffersAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) =>
        _sdk.ReadFrameBuffersAsync(device, cancellationToken);
}

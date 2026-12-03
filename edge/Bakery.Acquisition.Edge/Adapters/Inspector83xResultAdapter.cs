using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Infrastructure;
using Bakery.Acquisition.Edge.Services;

namespace Bakery.Acquisition.Edge.Adapters;

public interface IInspector83xResultAdapter
{
    Task<EdgeDeviceHealthSnapshot> ProbeAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task StartAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task StopAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    IAsyncEnumerable<InspectorResultEnvelope> ReadResultsAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);
}

public sealed class Inspector83xResultAdapter : IInspector83xResultAdapter
{
    private readonly IInspector83xTransport _transport;
    private readonly INicValidator _nicValidator;
    private readonly ILogger<Inspector83xResultAdapter> _logger;

    public Inspector83xResultAdapter(
        IInspector83xTransport transport,
        INicValidator nicValidator,
        ILogger<Inspector83xResultAdapter> logger)
    {
        _transport = transport;
        _nicValidator = nicValidator;
        _logger = logger;
    }

    public async Task<EdgeDeviceHealthSnapshot> ProbeAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        var nic = _nicValidator.Validate(device.HostNic);
        var discovery = await _transport.DiscoverAsync(device, cancellationToken);
        var blockers = new List<EdgeBlocker>();
        if (discovery.Blocker is not null) blockers.Add(discovery.Blocker);
        blockers.AddRange(nic.Warnings.Select(w => new EdgeBlocker(
            Code: "NIC_VALIDATION_WARNING",
            Severity: "WARNING",
            MissingDependency: w,
            ExpectedInterface: "VIS network path must be isolated and validated before production result ingestion.",
            TestPlan: "Validate Inspector83x private subnet, device reachability, selected result protocol, firewall rules and VIS timeout behavior on the industrial Edge PC.",
            FallbackSimulationContract: "VIS result simulation must remain non-production and explicitly labeled.",
            CreatedAtUtc: DateTime.UtcNow)));

        var state = discovery.Found && _transport.IsAvailable && nic.Found
            ? EdgeDeviceState.Configured
            : EdgeDeviceState.Blocked;

        var status = discovery.Found
            ? $"{device.DeviceKey} discovered. Result transport has not started."
            : $"{device.DeviceKey} is blocked until Inspector83x result protocol and physical device are validated.";

        if (!_transport.IsAvailable)
        {
            _logger.LogWarning("Inspector device {DeviceKey} blocked because no Inspector83x transport is bound. Runtime: {RuntimeDescription}", device.DeviceKey, _transport.RuntimeDescription);
        }

        return EdgeHealthFactory.FromOptions(
            device,
            state,
            status,
            isRealHardwareVerified: discovery.Found && _transport.IsAvailable,
            hardwareSourceIdentity: discovery.HardwareSourceIdentity,
            serialNumber: discovery.SerialNumber,
            macAddress: discovery.MacAddress ?? device.MacAddress,
            firmwareVersion: discovery.FirmwareVersion,
            blockers: blockers,
            nic: nic);
    }

    public Task StartAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        if (!_transport.IsAvailable)
        {
            throw new HardwareDependencyMissingException(MissingInspector83xTransport.InspectorBlocker(device));
        }

        return _transport.StartAsync(device, cancellationToken);
    }

    public Task StopAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) =>
        _transport.StopAsync(device, cancellationToken);

    public IAsyncEnumerable<InspectorResultEnvelope> ReadResultsAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) =>
        _transport.ReadResultsAsync(device, cancellationToken);
}

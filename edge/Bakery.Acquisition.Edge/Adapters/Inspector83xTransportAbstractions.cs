using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;

namespace Bakery.Acquisition.Edge.Adapters;

public interface IInspector83xTransport
{
    bool IsAvailable { get; }

    string RuntimeDescription { get; }

    Task<InspectorDiscoveryResult> DiscoverAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task StartAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    Task StopAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);

    IAsyncEnumerable<InspectorResultEnvelope> ReadResultsAsync(EdgeDeviceOptions device, CancellationToken cancellationToken);
}

public sealed record InspectorDiscoveryResult(
    bool Found,
    string? HardwareSourceIdentity,
    string? SerialNumber,
    string? MacAddress,
    string? FirmwareVersion,
    IReadOnlyDictionary<string, string?> RawMetadata,
    EdgeBlocker? Blocker);

public sealed class MissingInspector83xTransport : IInspector83xTransport
{
    public bool IsAvailable => false;

    public string RuntimeDescription => "Inspector83x result protocol is not selected or bound in this Phase 2 sandbox build.";

    public Task<InspectorDiscoveryResult> DiscoverAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        return Task.FromResult(new InspectorDiscoveryResult(
            Found: false,
            HardwareSourceIdentity: null,
            SerialNumber: null,
            MacAddress: null,
            FirmwareVersion: null,
            RawMetadata: new Dictionary<string, string?>
            {
                ["deviceKey"] = device.DeviceKey,
                ["expectedProtocol"] = device.Protocol,
                ["expectedIp"] = device.IpAddress,
                ["transport"] = RuntimeDescription
            },
            Blocker: InspectorBlocker(device)));
    }

    public Task StartAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) =>
        throw new HardwareDependencyMissingException(InspectorBlocker(device));

    public Task StopAsync(EdgeDeviceOptions device, CancellationToken cancellationToken) => Task.CompletedTask;

    public async IAsyncEnumerable<InspectorResultEnvelope> ReadResultsAsync(EdgeDeviceOptions device, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        throw new HardwareDependencyMissingException(InspectorBlocker(device));
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    public static EdgeBlocker InspectorBlocker(EdgeDeviceOptions device) => new(
        Code: "INSPECTOR83X_PROTOCOL_MISSING",
        Severity: "BLOCKER",
        MissingDependency: "Approved SICK Inspector83x result output protocol, device credentials/configuration, and physical Inspector83x hardware",
        ExpectedInterface: $"IInspector83xTransport must discover {device.DeviceKey}, read inspection result messages containing piece/cohort identity, encoder position, defect metadata, confidence, rule set/model version, lighting profile, result code and image token TTL, and surface VIS_RESULT_MISSING on timeout.",
        TestPlan: "Select and document the VIS protocol (TCP result output, REST/AppSpace, fieldbus bridge or vendor-supported alternative), configure a physical Inspector83x, trigger pieces with ENC_VIS, verify result timeout behavior, image token TTL and rule-set version propagation, then run hardware-in-the-loop adapter tests.",
        FallbackSimulationContract: "Simulation may be used only in non-production tests with explicit simulator labeling. ProductionMode must keep VIS_INSPECTOR BLOCKED/FAULTED instead of emitting synthetic inspection results.",
        CreatedAtUtc: DateTime.UtcNow);
}

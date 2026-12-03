using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public sealed class SimulatorAcquisitionSource : IAcquisitionSource
{
    public const string SourceId = "simulator";

    private readonly SimulatorManager _simulator;
    private readonly IOptions<AcquisitionOptions> _options;
    private readonly IOptions<IndustrialAcquisitionOptions> _industrialOptions;

    public SimulatorAcquisitionSource(
        SimulatorManager simulator,
        IOptions<AcquisitionOptions> options,
        IOptions<IndustrialAcquisitionOptions> industrialOptions)
    {
        _simulator = simulator;
        _options = options;
        _industrialOptions = industrialOptions;
    }

    public AcquisitionSourceDescriptor Descriptor { get; } = new(
        SourceId,
        "Built-in simulator acquisition source",
        AcquisitionSourceKind.Simulator,
        IsSimulator: true,
        IsImplemented: true,
        Capabilities: new[]
        {
            AcquisitionCapabilities.Measurements,
            AcquisitionCapabilities.VisionDefects,
            AcquisitionCapabilities.EncoderTelemetry,
            AcquisitionCapabilities.ProcessTelemetry,
            AcquisitionCapabilities.PackagingLoad,
            AcquisitionCapabilities.PackagingWeight,
            AcquisitionCapabilities.Health,
            AcquisitionCapabilities.SequenceTracking,
            AcquisitionCapabilities.BoundedBuffering
        },
        ImplementationNotes: "Uses the existing simulator loop as an acquisition adapter. It is not a real hardware driver.");

    public AcquisitionSourceHealth GetHealth()
    {
        var health = _simulator.GetAcquisitionHealth();
        var staleAfterSeconds = Math.Clamp(_options.Value.StaleAfterSeconds, 5, 3600);
        var now = DateTime.UtcNow;

        if (health.State == AcquisitionSourceState.Running &&
            health.LastEventUtc.HasValue &&
            (now - health.LastEventUtc.Value).TotalSeconds > staleAfterSeconds)
        {
            return health with
            {
                State = AcquisitionSourceState.Degraded,
                CheckedAtUtc = now,
                StatusMessage = $"Simulator is running but no acquisition event was observed in the last {staleAfterSeconds} seconds."
            };
        }

        return health with { CheckedAtUtc = now };
    }

    public async Task<AcquisitionStartResult> StartAsync(AcquisitionStartRequest request, CancellationToken cancellationToken = default)
    {
        var industrial = _industrialOptions.Value;
        if (industrial.ProductionMode && !industrial.AllowSimulatorInProduction)
        {
            return new AcquisitionStartResult(
                false,
                "Production industrial acquisition mode rejects simulator data. Configure a validated Edge source or explicitly disable ProductionMode for demos/tests.",
                null);
        }

        var result = await _simulator.StartAsync(request.ProductId, request.StartedBy);
        return new AcquisitionStartResult(result.ok, result.message, result.runId);
    }

    public Task<AcquisitionStopResult> StopAsync(string stoppedBy, CancellationToken cancellationToken = default)
    {
        var result = _simulator.Stop(stoppedBy);
        return Task.FromResult(new AcquisitionStopResult(result.ok, result.message));
    }
}

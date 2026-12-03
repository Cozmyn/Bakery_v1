using Bakery.Acquisition.Edge.Adapters;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Infrastructure;
using Microsoft.Extensions.Options;

namespace Bakery.Acquisition.Edge.Services;

public sealed class EdgeAcquisitionWorker : BackgroundService
{
    private readonly IOptionsMonitor<EdgeAcquisitionOptions> _options;
    private readonly ISickRulerCameraClient _rulerClient;
    private readonly IInspector83xResultAdapter _inspectorAdapter;
    private readonly IBackendPublisher _backendPublisher;
    private readonly IRawRingBufferStore _rawRingBufferStore;
    private readonly EdgeHealthState _healthState;
    private readonly ILogger<EdgeAcquisitionWorker> _logger;

    public EdgeAcquisitionWorker(
        IOptionsMonitor<EdgeAcquisitionOptions> options,
        ISickRulerCameraClient rulerClient,
        IInspector83xResultAdapter inspectorAdapter,
        IBackendPublisher backendPublisher,
        IRawRingBufferStore rawRingBufferStore,
        EdgeHealthState healthState,
        ILogger<EdgeAcquisitionWorker> logger)
    {
        _options = options;
        _rulerClient = rulerClient;
        _inspectorAdapter = inspectorAdapter;
        _backendPublisher = backendPublisher;
        _rawRingBufferStore = rawRingBufferStore;
        _healthState = healthState;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _healthState.SetServiceState(EdgeServiceState.Starting);
        var publisherTask = _backendPublisher.PublishLoopAsync(stoppingToken);

        _logger.LogInformation("Bakery.Acquisition.Edge starting. ProductionMode={ProductionMode}; HardwareRequired={HardwareRequired}; RejectSimulatorMeasurements={RejectSimulatorMeasurements}",
            _options.CurrentValue.ProductionMode,
            _options.CurrentValue.HardwareRequired,
            _options.CurrentValue.RejectSimulatorMeasurements);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await ProbeDevicesAsync(stoppingToken);
                await _rawRingBufferStore.SweepExpiredAsync(stoppingToken);

                var snapshot = _healthState.Snapshot();
                if (!_backendPublisher.TryEnqueueHealth(snapshot))
                {
                    _logger.LogWarning("Edge health queue is full. Backlog={BacklogCount}; health snapshot not accepted.", _backendPublisher.BacklogCount);
                }

                var interval = Math.Clamp(_options.CurrentValue.HealthPublishIntervalMs, 250, 60_000);
                await Task.Delay(interval, stoppingToken);
            }
        }
        finally
        {
            _healthState.SetServiceState(EdgeServiceState.Stopped);
            await StopDevicesAsync(CancellationToken.None);
            await publisherTask.WaitAsync(TimeSpan.FromSeconds(5)).ContinueWith(_ => { }, CancellationToken.None);
        }
    }

    private async Task ProbeDevicesAsync(CancellationToken cancellationToken)
    {
        foreach (var device in _options.CurrentValue.EnabledDevices())
        {
            try
            {
                var existing = _healthState.Snapshot().Devices.FirstOrDefault(x => string.Equals(x.DeviceKey, device.DeviceKey, StringComparison.OrdinalIgnoreCase));
                if (_healthState.DesiredRunning && existing?.State == EdgeDeviceState.Running)
                {
                    continue;
                }

                var snapshot = device.Kind switch
                {
                    EdgeDeviceKind.Ruler3D => await _rulerClient.ProbeAsync(device, cancellationToken),
                    EdgeDeviceKind.Inspector2D => await _inspectorAdapter.ProbeAsync(device, cancellationToken),
                    _ => EdgeHealthFactory.FromOptions(device, EdgeDeviceState.Blocked, $"Unsupported device kind {device.Kind}.")
                };

                if (_options.CurrentValue.ProductionMode && _options.CurrentValue.HardwareRequired && !snapshot.IsRealHardwareVerified)
                {
                    snapshot = snapshot with
                    {
                        State = EdgeDeviceState.Blocked,
                        StatusMessage = snapshot.StatusMessage + " ProductionMode requires verified physical hardware; simulator fallback is forbidden."
                    };
                }

                _healthState.UpsertDevice(snapshot);
            }
            catch (HardwareDependencyMissingException ex)
            {
                _logger.LogWarning(ex, "Hardware dependency missing for device {DeviceKey}", device.DeviceKey);
                _healthState.UpsertDevice(EdgeHealthFactory.FromOptions(
                    device,
                    EdgeDeviceState.Blocked,
                    ex.Message,
                    blockers: new[] { ex.Blocker }));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Device probe failed for {DeviceKey}", device.DeviceKey);
                _healthState.UpsertDevice(EdgeHealthFactory.FromOptions(
                    device,
                    EdgeDeviceState.Faulted,
                    "Unhandled device probe failure. See Edge logs.",
                    blockers: new[]
                    {
                        new EdgeBlocker(
                            Code: "DEVICE_PROBE_EXCEPTION",
                            Severity: "FAULT",
                            MissingDependency: ex.GetType().Name,
                            ExpectedInterface: "Adapter probe must return structured health or a blocker; unhandled exceptions are faults.",
                            TestPlan: "Review structured logs, reproduce with hardware-in-the-loop tests, and add a contract test for this failure mode.",
                            FallbackSimulationContract: "Do not emit simulator measurements for this fault in ProductionMode.",
                            CreatedAtUtc: DateTime.UtcNow)
                    }));
            }
        }
    }

    private async Task StopDevicesAsync(CancellationToken cancellationToken)
    {
        foreach (var device in _options.CurrentValue.EnabledDevices())
        {
            try
            {
                if (device.Kind == EdgeDeviceKind.Ruler3D)
                {
                    await _rulerClient.StopAsync(device, cancellationToken);
                }
                else if (device.Kind == EdgeDeviceKind.Inspector2D)
                {
                    await _inspectorAdapter.StopAsync(device, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to stop device {DeviceKey} during Edge shutdown.", device.DeviceKey);
            }
        }
    }
}

using System.Collections.Concurrent;
using Bakery.Acquisition.Edge.Adapters;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Microsoft.Extensions.Options;

namespace Bakery.Acquisition.Edge.Services;

public sealed class EdgeDeviceStreamSupervisor : BackgroundService
{
    private readonly IOptionsMonitor<EdgeAcquisitionOptions> _options;
    private readonly ISickRulerCameraClient _rulerClient;
    private readonly IInspector83xResultAdapter _inspectorAdapter;
    private readonly EdgeHealthState _healthState;
    private readonly ICalibration3DPreviewStore _calibrationPreview;
    private readonly ILogger<EdgeDeviceStreamSupervisor> _logger;
    private readonly ConcurrentDictionary<string, Task> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public EdgeDeviceStreamSupervisor(
        IOptionsMonitor<EdgeAcquisitionOptions> options,
        ISickRulerCameraClient rulerClient,
        IInspector83xResultAdapter inspectorAdapter,
        EdgeHealthState healthState,
        ICalibration3DPreviewStore calibrationPreview,
        ILogger<EdgeDeviceStreamSupervisor> logger)
    {
        _options = options;
        _rulerClient = rulerClient;
        _inspectorAdapter = inspectorAdapter;
        _healthState = healthState;
        _calibrationPreview = calibrationPreview;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var device in _options.CurrentValue.EnabledDevices())
            {
                if (!_healthState.DesiredRunning)
                {
                    continue;
                }

                _sessions.AddOrUpdate(
                    device.DeviceKey,
                    _ => Task.Run(() => RunDeviceSessionAsync(device, stoppingToken), stoppingToken),
                    (_, existing) => existing.IsCompleted ? Task.Run(() => RunDeviceSessionAsync(device, stoppingToken), stoppingToken) : existing);
            }

            await Task.Delay(500, stoppingToken);
        }
    }

    private async Task RunDeviceSessionAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        var failures = 0;
        while (!cancellationToken.IsCancellationRequested && _healthState.DesiredRunning)
        {
            try
            {
                _healthState.UpsertDevice(EdgeHealthFactory.FromOptions(device, EdgeDeviceState.Connecting, "Connecting to industrial acquisition device."));
                if (device.Kind == EdgeDeviceKind.Ruler3D)
                {
                    await RunRulerSessionAsync(device, cancellationToken);
                }
                else if (device.Kind == EdgeDeviceKind.Inspector2D)
                {
                    await RunInspectorSessionAsync(device, cancellationToken);
                }
                else
                {
                    throw new InvalidOperationException($"Unsupported Edge device kind {device.Kind} for {device.DeviceKey}.");
                }

                failures = 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                failures++;
                _healthState.ApplyDeviceFault(device, ex, failures);
                var delay = ComputeReconnectDelay(failures);
                _logger.LogWarning(ex, "Device session failed for {DeviceKey}; failures={Failures}; reconnectDelayMs={DelayMs}", device.DeviceKey, failures, delay.TotalMilliseconds);
                await Task.Delay(delay, cancellationToken);
            }
        }

        await StopDeviceAsync(device, CancellationToken.None);
    }

    private async Task RunRulerSessionAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        await _rulerClient.StartAsync(device, cancellationToken);
        _healthState.UpsertDevice(EdgeHealthFactory.FromOptions(device, EdgeDeviceState.Running, "Ruler acquisition started; waiting for SDK frame buffers.", isRealHardwareVerified: true));

        await foreach (var frame in _rulerClient.ReadFrameBuffersAsync(device, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _calibrationPreview.ObserveRulerFrame(device, frame);
            _healthState.ApplyRulerFrame(device, frame);
        }
    }

    private async Task RunInspectorSessionAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
    {
        await _inspectorAdapter.StartAsync(device, cancellationToken);
        _healthState.UpsertDevice(EdgeHealthFactory.FromOptions(device, EdgeDeviceState.Running, "Inspector83x result adapter started; waiting for inspection results.", isRealHardwareVerified: true));

        await foreach (var result in _inspectorAdapter.ReadResultsAsync(device, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _healthState.ApplyInspectorResult(device, result);
        }
    }

    private async Task StopDeviceAsync(EdgeDeviceOptions device, CancellationToken cancellationToken)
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
            _healthState.UpsertDevice(EdgeHealthFactory.FromOptions(device, EdgeDeviceState.Stopped, "Acquisition stopped by operator or service shutdown."));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to stop device {DeviceKey} during stream supervisor shutdown.", device.DeviceKey);
        }
    }

    private TimeSpan ComputeReconnectDelay(int failures)
    {
        var stability = _options.CurrentValue.Stability;
        var initial = Math.Clamp(stability.ReconnectInitialDelayMs, 100, 60_000);
        var max = Math.Clamp(stability.ReconnectMaxDelayMs, initial, 300_000);
        var delay = Math.Min(max, initial * Math.Pow(2, Math.Max(0, failures - 1)));
        return TimeSpan.FromMilliseconds(delay);
    }
}

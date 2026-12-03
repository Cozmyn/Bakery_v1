using System.Collections.Concurrent;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Infrastructure;
using Microsoft.Extensions.Options;

namespace Bakery.Acquisition.Edge.Services;

public sealed class EdgeHealthState
{
    private readonly ConcurrentDictionary<string, EdgeDeviceHealthSnapshot> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _lastFrameAtUtc = new(StringComparer.OrdinalIgnoreCase);
    private readonly IOptionsMonitor<EdgeAcquisitionOptions> _options;
    private readonly IBackendPublisher _publisher;
    private readonly IRawRingBufferStore _rawRingBuffer;
    private readonly IEdgeAlarmEvaluator _alarmEvaluator;
    private volatile bool _desiredRunning;
    private volatile EdgeServiceState _serviceState = EdgeServiceState.Starting;

    public EdgeHealthState(
        IOptionsMonitor<EdgeAcquisitionOptions> options,
        IBackendPublisher publisher,
        IRawRingBufferStore rawRingBuffer,
        IEdgeAlarmEvaluator alarmEvaluator)
    {
        _options = options;
        _publisher = publisher;
        _rawRingBuffer = rawRingBuffer;
        _alarmEvaluator = alarmEvaluator;
        foreach (var device in options.CurrentValue.EnabledDevices())
        {
            _devices[device.DeviceKey] = EdgeHealthFactory.FromOptions(
                device,
                EdgeDeviceState.Configured,
                "Configured but not yet probed against hardware.");
        }
    }

    public bool DesiredRunning => _desiredRunning;

    public void SetDesiredRunning(bool desiredRunning) => _desiredRunning = desiredRunning;

    public void SetServiceState(EdgeServiceState state) => _serviceState = state;

    public void UpsertDevice(EdgeDeviceHealthSnapshot snapshot) => _devices[snapshot.DeviceKey] = snapshot;

    public void ApplyRulerFrame(EdgeDeviceOptions device, RulerFrameBufferEnvelope frame)
    {
        _lastFrameAtUtc[device.DeviceKey] = frame.TsUtc;
        _devices.AddOrUpdate(device.DeviceKey,
            _ => EdgeHealthFactory.FromOptions(device, EdgeDeviceState.Running, "Receiving Ruler frame buffers."),
            (_, previous) => previous with
            {
                State = EdgeDeviceState.Running,
                CheckedAtUtc = frame.TsUtc,
                IsRealHardwareVerified = true,
                HardwareSourceIdentity = previous.HardwareSourceIdentity ?? frame.SdkMetadata.GetValueOrDefault("DeviceID"),
                AcquisitionSequence = frame.AcquisitionSequence,
                FrameId = frame.FrameId,
                ReadFrameBufferCount = previous.ReadFrameBufferCount + 1,
                ReadProfileCount = previous.ReadProfileCount + frame.ProfileCount,
                ValidProfileCount = previous.ValidProfileCount + frame.ValidProfileCount,
                InvalidProfileCount = previous.InvalidProfileCount + frame.InvalidProfileCount,
                DroppedFrameCount = Math.Max(previous.DroppedFrameCount, frame.DroppedFrameCount),
                MissedTriggerCount = Math.Max(previous.MissedTriggerCount, frame.MissedTriggerCount),
                ResendPacketCount = Math.Max(previous.ResendPacketCount, frame.ResendPacketCount),
                ProfileRateHz = ComputeProfileRate(previous, frame),
                EncoderPositionMm = frame.EncoderPositionMm,
                StatusMessage = "Receiving Ruler SDK frame buffers.",
                QualityFlags = MergeQualityFlags(previous.QualityFlags, QualityFlagsFromFrame(frame)),
                Blockers = Array.Empty<EdgeBlocker>()
            });
    }

    public void ApplyInspectorResult(EdgeDeviceOptions device, InspectorResultEnvelope result)
    {
        _lastFrameAtUtc[device.DeviceKey] = result.TsUtc;
        _devices.AddOrUpdate(device.DeviceKey,
            _ => EdgeHealthFactory.FromOptions(device, EdgeDeviceState.Running, "Receiving Inspector83x results."),
            (_, previous) => previous with
            {
                State = EdgeDeviceState.Running,
                CheckedAtUtc = result.TsUtc,
                IsRealHardwareVerified = true,
                AcquisitionSequence = result.InspectionSequence,
                ReadFrameBufferCount = previous.ReadFrameBufferCount + result.ReadFrameBufferCount,
                EncoderPositionMm = result.EncoderPositionMm,
                StatusMessage = "Receiving Inspector83x inspection results.",
                QualityFlags = MergeQualityFlags(previous.QualityFlags, QualityFlagsFromJson(result.QualityFlagsJson)),
                Blockers = Array.Empty<EdgeBlocker>()
            });
    }

    public void ApplyDeviceFault(EdgeDeviceOptions device, Exception exception, int consecutiveFailures)
    {
        var blocker = exception is HardwareDependencyMissingException missing
            ? missing.Blocker
            : new EdgeBlocker(
                Code: "EDGE_DEVICE_STREAM_FAILURE",
                Severity: consecutiveFailures >= _options.CurrentValue.Stability.MaxConsecutiveReadFailuresBeforeFault ? "FAULT" : "WARNING",
                MissingDependency: exception.GetType().Name,
                ExpectedInterface: "Device stream loop must read SDK/result data continuously or reconnect with bounded backoff.",
                TestPlan: "Run camera unplug, power-cycle, VIS timeout and backend slowdown tests. Confirm FAULTED/DEGRADED health, alarms and backend gap records.",
                FallbackSimulationContract: "Do not emit simulator data as real hardware in production mode.",
                CreatedAtUtc: DateTime.UtcNow);

        var state = exception is HardwareDependencyMissingException
            ? EdgeDeviceState.Blocked
            : consecutiveFailures >= _options.CurrentValue.Stability.MaxConsecutiveReadFailuresBeforeFault ? EdgeDeviceState.Faulted : EdgeDeviceState.Degraded;

        UpsertDevice(EdgeHealthFactory.FromOptions(
            device,
            state,
            $"Device stream failure after {consecutiveFailures} consecutive failure(s): {exception.Message}",
            blockers: new[] { blocker }));
    }

    public EdgeHealthSnapshot Snapshot()
    {
        var options = _options.CurrentValue;
        var devices = _devices.Values.OrderBy(x => x.DeviceKey, StringComparer.OrdinalIgnoreCase).ToArray();
        var blockers = devices.SelectMany(x => x.Blockers).ToArray();
        var faulted = devices.Count(x => x.State == EdgeDeviceState.Faulted);
        var blocked = devices.Count(x => x.State == EdgeDeviceState.Blocked);
        var running = devices.Count(x => x.State == EdgeDeviceState.Running);
        var raw = _rawRingBuffer.Snapshot();

        var serviceState = _serviceState;
        if (faulted > 0) serviceState = EdgeServiceState.Faulted;
        else if (blocked > 0) serviceState = EdgeServiceState.Degraded;
        else if (devices.Length > 0 && running == devices.Length) serviceState = EdgeServiceState.Ready;

        var deadLetters = new EdgeDeadLetterSummary(
            _publisher.DeadLetterCount,
            _publisher.LastDeadLetterUtc,
            _publisher.LastDeadLetterReason,
            _publisher.DeadLetterPath);

        var alarms = _alarmEvaluator.Evaluate(options, devices, _publisher.BacklogCount, _publisher.BacklogCapacity, raw);

        var snapshot = new EdgeHealthSnapshot(
            ServiceId: "Bakery.Acquisition.Edge",
            State: serviceState,
            CheckedAtUtc: DateTime.UtcNow,
            ProductionMode: options.ProductionMode,
            HardwareRequired: options.HardwareRequired,
            RejectSimulatorMeasurements: options.RejectSimulatorMeasurements,
            DeviceCount: devices.Length,
            RunningDeviceCount: running,
            BlockedDeviceCount: blocked,
            FaultedDeviceCount: faulted,
            EdgeBacklogCount: _publisher.BacklogCount,
            EdgeBacklogCapacity: _publisher.BacklogCapacity,
            DeadLetters: deadLetters,
            RawRingBuffer: raw,
            Devices: devices,
            Blockers: blockers,
            Alarms: alarms);

        EdgePrometheusMetrics.Observe(snapshot);
        return snapshot;
    }

    private static decimal? ComputeProfileRate(EdgeDeviceHealthSnapshot previous, RulerFrameBufferEnvelope frame)
    {
        var elapsed = (decimal)Math.Max(0.001, (frame.TsUtc - previous.CheckedAtUtc).TotalSeconds);
        return Math.Round(frame.ProfileCount / elapsed, 2);
    }

    private static IReadOnlyList<string> QualityFlagsFromFrame(RulerFrameBufferEnvelope frame)
    {
        var flags = new List<string>();
        if (frame.DroppedFrameCount > 0) flags.Add("DROPPED_FRAMES");
        if (frame.MissedTriggerCount > 0) flags.Add("MISSED_TRIGGERS");
        if (frame.InvalidProfileCount > 0) flags.Add("INVALID_PROFILES");
        return flags;
    }

    private static IReadOnlyList<string> QualityFlagsFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<string[]>(json) ?? Array.Empty<string>();
        }
        catch
        {
            return new[] { "QUALITY_FLAGS_PARSE_FAILED" };
        }
    }

    private static IReadOnlyList<string> MergeQualityFlags(IReadOnlyList<string> existing, IReadOnlyList<string> incoming) =>
        existing.Concat(incoming).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToArray();
}

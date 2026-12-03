using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;

namespace Bakery.Acquisition.Edge.Services;

public interface IEdgeAlarmEvaluator
{
    IReadOnlyList<EdgeAlarm> Evaluate(
        EdgeAcquisitionOptions options,
        IReadOnlyList<EdgeDeviceHealthSnapshot> devices,
        long backlogCount,
        int backlogCapacity,
        RawRingBufferSnapshot? rawRingBuffer);
}

public sealed class EdgeAlarmEvaluator : IEdgeAlarmEvaluator
{
    public IReadOnlyList<EdgeAlarm> Evaluate(
        EdgeAcquisitionOptions options,
        IReadOnlyList<EdgeDeviceHealthSnapshot> devices,
        long backlogCount,
        int backlogCapacity,
        RawRingBufferSnapshot? rawRingBuffer)
    {
        var alarms = new List<EdgeAlarm>();
        var now = DateTime.UtcNow;
        var stability = options.Stability;

        foreach (var device in devices)
        {
            if (device.State is EdgeDeviceState.Faulted or EdgeDeviceState.Blocked)
            {
                alarms.Add(new EdgeAlarm(
                    Code: device.State == EdgeDeviceState.Faulted ? "CAMERA_FAULTED" : "HARDWARE_BLOCKED",
                    Severity: device.State == EdgeDeviceState.Faulted ? EdgeAlarmSeverity.Critical : EdgeAlarmSeverity.Warning,
                    DeviceKey: device.DeviceKey,
                    Message: device.StatusMessage,
                    RaisedAtUtc: now,
                    Evidence: Evidence(device, ("state", device.State.ToString()), ("verified", device.IsRealHardwareVerified.ToString()))));
            }

            var ageSeconds = Math.Max(0, (now - device.CheckedAtUtc).TotalSeconds);
            if (ageSeconds > Math.Max(1, stability.DeviceStaleSeconds))
            {
                alarms.Add(new EdgeAlarm(
                    Code: "STALE_DEVICE_HEALTH",
                    Severity: EdgeAlarmSeverity.Warning,
                    DeviceKey: device.DeviceKey,
                    Message: $"No device health update for {ageSeconds:F1}s.",
                    RaisedAtUtc: now,
                    Evidence: Evidence(device, ("ageSeconds", ageSeconds.ToString("F1")), ("thresholdSeconds", stability.DeviceStaleSeconds.ToString()))));
            }

            if (device.DroppedFrameCount > 0)
            {
                alarms.Add(new EdgeAlarm(
                    Code: "DROPPED_FRAMES",
                    Severity: device.DroppedFrameCount > 1 ? EdgeAlarmSeverity.Critical : EdgeAlarmSeverity.Warning,
                    DeviceKey: device.DeviceKey,
                    Message: $"Dropped frame count is {device.DroppedFrameCount}.",
                    RaisedAtUtc: now,
                    Evidence: Evidence(device, ("droppedFrameCount", device.DroppedFrameCount.ToString()))));
            }

            if (device.MissedTriggerCount > 0)
            {
                alarms.Add(new EdgeAlarm(
                    Code: "MISSED_TRIGGERS",
                    Severity: device.MissedTriggerCount > 1 ? EdgeAlarmSeverity.Critical : EdgeAlarmSeverity.Warning,
                    DeviceKey: device.DeviceKey,
                    Message: $"Missed trigger count is {device.MissedTriggerCount}.",
                    RaisedAtUtc: now,
                    Evidence: Evidence(device, ("missedTriggerCount", device.MissedTriggerCount.ToString()))));
            }

            if (device.EncoderSpeedMps.GetValueOrDefault() > stability.EncoderMovingThresholdMps && device.ProfileRateHz.GetValueOrDefault() <= 0 && device.Kind == EdgeDeviceKind.Ruler3D)
            {
                alarms.Add(new EdgeAlarm(
                    Code: "NO_PROFILES_WHILE_ENCODER_MOVING",
                    Severity: EdgeAlarmSeverity.Critical,
                    DeviceKey: device.DeviceKey,
                    Message: "Encoder indicates motion but no profile rate is available.",
                    RaisedAtUtc: now,
                    Evidence: Evidence(device, ("encoderSpeedMps", device.EncoderSpeedMps?.ToString()), ("profileRateHz", device.ProfileRateHz?.ToString()))));
            }

            foreach (var flag in device.QualityFlags)
            {
                if (string.Equals(flag, "LOW_PROFILE_FIDELITY", StringComparison.OrdinalIgnoreCase) || string.Equals(flag, "VIS_RESULT_MISSING", StringComparison.OrdinalIgnoreCase))
                {
                    alarms.Add(new EdgeAlarm(
                        Code: flag,
                        Severity: flag == "LOW_PROFILE_FIDELITY" ? EdgeAlarmSeverity.Critical : EdgeAlarmSeverity.Warning,
                        DeviceKey: device.DeviceKey,
                        Message: $"Device quality flag {flag} is active.",
                        RaisedAtUtc: now,
                        Evidence: Evidence(device, ("qualityFlag", flag))));
                }
            }
        }

        if (backlogCapacity > 0)
        {
            var fill = backlogCount / (decimal)backlogCapacity;
            if (fill >= stability.BacklogHighFillPct)
            {
                alarms.Add(new EdgeAlarm(
                    Code: "EDGE_BACKLOG_HIGH",
                    Severity: fill >= 0.95m ? EdgeAlarmSeverity.Critical : EdgeAlarmSeverity.Warning,
                    DeviceKey: "EDGE",
                    Message: $"Edge backend publish backlog is {backlogCount}/{backlogCapacity} ({fill:P1}).",
                    RaisedAtUtc: now,
                    Evidence: new Dictionary<string, string?>
                    {
                        ["backlogCount"] = backlogCount.ToString(),
                        ["backlogCapacity"] = backlogCapacity.ToString(),
                        ["fillPct"] = Math.Round(fill * 100m, 2).ToString()
                    }));
            }
        }

        if (rawRingBuffer is not null && rawRingBuffer.Status != "OK" && rawRingBuffer.Exists)
        {
            alarms.Add(new EdgeAlarm(
                Code: rawRingBuffer.Status == "CRITICAL" ? "RAW_RING_BUFFER_CRITICAL" : "RAW_RING_BUFFER_HIGH",
                Severity: rawRingBuffer.Status == "CRITICAL" ? EdgeAlarmSeverity.Critical : EdgeAlarmSeverity.Warning,
                DeviceKey: "EDGE",
                Message: $"Raw ring buffer status is {rawRingBuffer.Status}; fill is {rawRingBuffer.FillPct}%.",
                RaisedAtUtc: now,
                Evidence: new Dictionary<string, string?>
                {
                    ["rootPath"] = rawRingBuffer.RootPath,
                    ["totalBytes"] = rawRingBuffer.TotalBytes.ToString(),
                    ["maxBytes"] = rawRingBuffer.MaxBytes.ToString(),
                    ["fillPct"] = rawRingBuffer.FillPct.ToString()
                }));
        }

        return alarms;
    }

    private static IReadOnlyDictionary<string, string?> Evidence(EdgeDeviceHealthSnapshot device, params (string Key, string? Value)[] values)
    {
        var dict = new Dictionary<string, string?>
        {
            ["deviceKey"] = device.DeviceKey,
            ["state"] = device.State.ToString(),
            ["checkedAtUtc"] = device.CheckedAtUtc.ToString("O")
        };
        foreach (var (key, value) in values)
        {
            dict[key] = value;
        }
        return dict;
    }
}

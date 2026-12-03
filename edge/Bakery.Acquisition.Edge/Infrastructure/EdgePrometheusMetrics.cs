using Bakery.Acquisition.Edge.Contracts;
using Prometheus;

namespace Bakery.Acquisition.Edge.Infrastructure;

public static class EdgePrometheusMetrics
{
    private static readonly Gauge CameraConnected = Metrics.CreateGauge("camera_connected", "1 when the camera hardware source is verified and running, otherwise 0.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraState = Metrics.CreateGauge("camera_state", "Numeric EdgeDeviceState value by device.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraProfileRateHz = Metrics.CreateGauge("camera_profile_rate_hz", "Current Ruler profile rate in Hz.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraReadFrameBuffersTotal = Metrics.CreateGauge("camera_read_frame_buffers_total", "Total SDK frame buffers observed by Edge.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraReadProfilesTotal = Metrics.CreateGauge("camera_read_profiles_total", "Total Ruler profiles observed by Edge.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraValidProfilesTotal = Metrics.CreateGauge("camera_valid_profiles_total", "Total valid Ruler profiles observed by Edge.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraDroppedFramesTotal = Metrics.CreateGauge("camera_dropped_frames_total", "Dropped SDK frame count surfaced by adapter.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraMissedTriggersTotal = Metrics.CreateGauge("camera_missed_triggers_total", "Missed trigger count surfaced by adapter.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraResendPacketsTotal = Metrics.CreateGauge("camera_resend_packets_total", "Resend packet count surfaced by transport.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge CameraLastEventAgeSeconds = Metrics.CreateGauge("camera_last_event_age_seconds", "Seconds since last device health or frame event.", new GaugeConfiguration { LabelNames = new[] { "deviceKey" } });
    private static readonly Gauge EncoderPositionMm = Metrics.CreateGauge("encoder_position_mm", "Encoder position in millimeters when available.", new GaugeConfiguration { LabelNames = new[] { "encoderKey" } });
    private static readonly Gauge EncoderSpeedMps = Metrics.CreateGauge("encoder_speed_mps", "Encoder speed in meters per second when available.", new GaugeConfiguration { LabelNames = new[] { "encoderKey" } });
    private static readonly Gauge AcquisitionEdgeBacklogCount = Metrics.CreateGauge("acquisition_edge_backlog_count", "Current Edge backend publish backlog.");
    private static readonly Gauge AcquisitionEdgeDeadLetterCount = Metrics.CreateGauge("acquisition_edge_deadletter_count", "Number of dead-lettered Edge ingest batches.");
    private static readonly Gauge RawRingBufferFillPct = Metrics.CreateGauge("acquisition_raw_ring_buffer_fill_pct", "Current raw ring buffer fill percentage.");

    public static void Observe(EdgeHealthSnapshot snapshot)
    {
        var now = DateTime.UtcNow;
        foreach (var device in snapshot.Devices)
        {
            CameraConnected.WithLabels(device.DeviceKey).Set(device.State == EdgeDeviceState.Running && device.IsRealHardwareVerified ? 1 : 0);
            CameraState.WithLabels(device.DeviceKey).Set((int)device.State);
            CameraProfileRateHz.WithLabels(device.DeviceKey).Set((double)(device.ProfileRateHz ?? 0));
            CameraReadFrameBuffersTotal.WithLabels(device.DeviceKey).Set(device.ReadFrameBufferCount);
            CameraReadProfilesTotal.WithLabels(device.DeviceKey).Set(device.ReadProfileCount);
            CameraValidProfilesTotal.WithLabels(device.DeviceKey).Set(device.ValidProfileCount);
            CameraDroppedFramesTotal.WithLabels(device.DeviceKey).Set(device.DroppedFrameCount);
            CameraMissedTriggersTotal.WithLabels(device.DeviceKey).Set(device.MissedTriggerCount);
            CameraResendPacketsTotal.WithLabels(device.DeviceKey).Set(device.ResendPacketCount);
            CameraLastEventAgeSeconds.WithLabels(device.DeviceKey).Set(Math.Max(0, (now - device.CheckedAtUtc).TotalSeconds));
            EncoderPositionMm.WithLabels(device.EncoderKey).Set((double)(device.EncoderPositionMm ?? 0));
            EncoderSpeedMps.WithLabels(device.EncoderKey).Set((double)(device.EncoderSpeedMps ?? 0));
        }

        AcquisitionEdgeBacklogCount.Set(snapshot.EdgeBacklogCount);
        AcquisitionEdgeDeadLetterCount.Set(snapshot.DeadLetters.Count);
        RawRingBufferFillPct.Set((double)(snapshot.RawRingBuffer?.FillPct ?? 0));
    }
}

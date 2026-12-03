using System.Text.Json;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;

namespace Bakery.Acquisition.Edge.Infrastructure;

public static class EdgeIngestMapper
{
    public static EdgeIndustrialAcquisitionIngestRequest FromHealthSnapshot(EdgeHealthSnapshot snapshot)
    {
        var devices = snapshot.Devices.Select(d => new EdgeIndustrialDeviceIngestDto
        {
            DeviceKey = d.DeviceKey,
            Role = d.Kind == EdgeDeviceKind.Ruler3D ? "RULER_3D" : d.Kind == EdgeDeviceKind.Inspector2D ? "VIS_2D_INSPECTION" : "UNKNOWN",
            Vendor = d.Vendor,
            Model = d.Model,
            SerialNumber = d.SerialNumber,
            MacAddress = d.MacAddress,
            IpAddress = d.IpAddress,
            HostNic = d.HostNic,
            Protocol = d.Protocol,
            FirmwareVersion = d.FirmwareVersion,
            HealthState = d.State.ToString().ToUpperInvariant(),
            IsEnabled = true,
            LastSeenUtc = d.IsRealHardwareVerified ? d.CheckedAtUtc : null
        }).ToArray();

        var encoders = snapshot.Devices.Select(d => new EdgeIndustrialEncoderIngestDto
        {
            EncoderKey = d.EncoderKey,
            DeviceKey = d.DeviceKey,
            SignalType = d.Kind == EdgeDeviceKind.Inspector2D ? "INSPECTOR_TRIGGER_ENCODER" : "RS422_QUADRATURE",
            LastPositionMm = d.EncoderPositionMm,
            LastFrequencyHz = d.EncoderSpeedMps.HasValue ? Math.Round(d.EncoderSpeedMps.Value * 1000m, 3) : null,
            Quality = d.QualityFlags.Contains("ENCODER_UNSTABLE") ? "NOISY" : d.QualityFlags.Contains("ENCODER_STOPPED") ? "STOPPED" : d.EncoderPositionMm.HasValue ? "OK" : "UNKNOWN",
            LastSeenUtc = d.EncoderPositionMm.HasValue ? d.CheckedAtUtc : null
        }).ToArray();

        var healthEvents = snapshot.Devices.Select(d => new EdgeCameraHealthIngestDto
        {
            DeviceKey = d.DeviceKey,
            TsUtc = d.CheckedAtUtc,
            State = d.State.ToString().ToUpperInvariant(),
            LinkSpeedMbps = d.Nic?.LinkSpeedMbps is null ? null : (int)Math.Min(int.MaxValue, d.Nic.LinkSpeedMbps.Value),
            ProfileRateHz = d.ProfileRateHz,
            FrameRateHz = d.Kind == EdgeDeviceKind.Inspector2D && d.ReadFrameBufferCount > 0 ? d.ReadFrameBufferCount : null,
            DroppedFrameCount = d.DroppedFrameCount,
            MissedTriggerCount = d.MissedTriggerCount,
            ResendCount = d.ResendPacketCount,
            BufferFillPct = d.BufferFillPct,
            TemperatureC = d.TemperatureC,
            EdgeBacklogCount = (int)Math.Min(int.MaxValue, snapshot.EdgeBacklogCount),
            LastFrameId = d.FrameId,
            LastProfileIndex = d.ReadProfileCount > 0 ? d.ReadProfileCount : null,
            QualityFlagsJson = JsonSerializer.Serialize(d.QualityFlags)
        }).ToArray();

        return new EdgeIndustrialAcquisitionIngestRequest
        {
            BatchId = Guid.NewGuid(),
            EdgeNodeId = snapshot.ServiceId,
            EdgeInstanceId = Environment.MachineName,
            PublishedAtUtc = snapshot.CheckedAtUtc,
            IsSimulator = false,
            SourceMode = "REAL_HARDWARE",
            EdgeBacklogCount = (int)Math.Min(int.MaxValue, snapshot.EdgeBacklogCount),
            Devices = devices,
            Encoders = encoders,
            HealthEvents = healthEvents
        };
    }


    public static EdgeIndustrialAcquisitionIngestRequest FromBeltBaselineSnapshot(Calibration3DBeltBaselineSnapshot baseline, long backlogCount)
    {
        return new EdgeIndustrialAcquisitionIngestRequest
        {
            BatchId = Guid.NewGuid(),
            EdgeNodeId = "Bakery.Acquisition.Edge",
            EdgeInstanceId = Environment.MachineName,
            PublishedAtUtc = DateTime.UtcNow,
            IsSimulator = false,
            SourceMode = "REAL_HARDWARE",
            EdgeBacklogCount = (int)Math.Min(int.MaxValue, backlogCount),
            BeltCalibrationSnapshots = new[]
            {
                new EdgeRulerBeltCalibrationSnapshotIngestDto
                {
                    DeviceKey = baseline.DeviceKey,
                    CalibrationVersion = baseline.CalibrationVersion ?? $"unknown-{DateTime.UtcNow:yyyyMMddHHmmss}",
                    CapturedAtUtc = baseline.CapturedAtUtc ?? DateTime.UtcNow,
                    CapturedBy = baseline.CapturedBy,
                    SampleCount = baseline.SampleCount,
                    PlaneA = baseline.PlaneA,
                    PlaneB = baseline.PlaneB,
                    PlaneC = baseline.PlaneC,
                    MinHeightMm = baseline.MinHeightMm,
                    MaxHeightMm = baseline.MaxHeightMm,
                    StdDevMm = baseline.StdDevMm,
                    MaxAbsResidualMm = baseline.MaxAbsResidualMm,
                    Quality = baseline.Quality,
                    ThresholdsJson = "{}",
                    QualityFlagsJson = baseline.Status == "ACTIVE" ? "[]" : "[\"BASELINE_NOT_ACTIVE\"]",
                    IsActive = baseline.Status == "ACTIVE"
                }
            }
        };
    }

    public static EdgeIndustrialAcquisitionIngestRequest FromRawCaptureReference(RawCaptureReferenceEnvelope reference, long backlogCount)
    {
        return new EdgeIndustrialAcquisitionIngestRequest
        {
            BatchId = Guid.NewGuid(),
            EdgeNodeId = "Bakery.Acquisition.Edge",
            EdgeInstanceId = Environment.MachineName,
            PublishedAtUtc = DateTime.UtcNow,
            IsSimulator = false,
            SourceMode = "REAL_HARDWARE",
            EdgeBacklogCount = (int)Math.Min(int.MaxValue, backlogCount),
            RawCaptureReferences = new[]
            {
                new EdgeRawCaptureReferenceIngestDto
                {
                    RunId = reference.RunId,
                    PieceUid = reference.PieceUid,
                    DeviceKey = reference.DeviceKey,
                    ObjectKey = reference.ObjectKey,
                    StorageKind = reference.StorageKind,
                    ExpiresAtUtc = reference.ExpiresAtUtc,
                    TriggerReason = reference.TriggerReason,
                    SizeBytes = reference.SizeBytes
                }
            }
        };
    }
}

using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;

namespace Bakery.Acquisition.Edge.Services;

public static class EdgeHealthFactory
{
    public static EdgeDeviceHealthSnapshot FromOptions(
        EdgeDeviceOptions device,
        EdgeDeviceState state,
        string status,
        bool isRealHardwareVerified = false,
        string? hardwareSourceIdentity = null,
        string? serialNumber = null,
        string? macAddress = null,
        string? firmwareVersion = null,
        IReadOnlyList<EdgeBlocker>? blockers = null,
        NicValidationSnapshot? nic = null) => new(
            DeviceKey: device.DeviceKey,
            Kind: device.Kind,
            State: state,
            CheckedAtUtc: DateTime.UtcNow,
            Vendor: device.Vendor,
            Model: device.Model,
            IpAddress: device.IpAddress,
            MacAddress: macAddress,
            SerialNumber: serialNumber,
            FirmwareVersion: firmwareVersion,
            HostNic: device.HostNic,
            Protocol: device.Protocol,
            EncoderKey: device.EncoderKey,
            IsRealHardwareVerified: isRealHardwareVerified,
            HardwareSourceIdentity: hardwareSourceIdentity,
            AcquisitionSequence: null,
            FrameId: null,
            ReadFrameBufferCount: 0,
            ReadProfileCount: 0,
            ValidProfileCount: 0,
            InvalidProfileCount: 0,
            DroppedFrameCount: 0,
            MissedTriggerCount: 0,
            ResendPacketCount: 0,
            ProfileRateHz: null,
            EncoderPositionMm: null,
            EncoderSpeedMps: null,
            BufferFillPct: null,
            TemperatureC: null,
            ConfigHash: null,
            CalibrationVersion: null,
            StatusMessage: status,
            QualityFlags: state is EdgeDeviceState.Blocked or EdgeDeviceState.Faulted ? new[] { "HARDWARE_NOT_VERIFIED" } : Array.Empty<string>(),
            Blockers: blockers ?? Array.Empty<EdgeBlocker>(),
            Nic: nic);
}

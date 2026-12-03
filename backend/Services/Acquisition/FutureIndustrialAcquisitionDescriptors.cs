namespace Bakery.Api.Services;

public static class FutureIndustrialAcquisitionDescriptors
{
    public static IReadOnlyList<AcquisitionSourceDescriptor> PlannedAdapters { get; } = new[]
    {
        new AcquisitionSourceDescriptor(
            "industrial-sick-edge",
            "Planned Bakery.Acquisition.Edge source for SICK Ruler3000/Ruler3120 + Inspector83x",
            AcquisitionSourceKind.IndustrialEdge,
            IsSimulator: false,
            IsImplemented: false,
            Capabilities: new[]
            {
                AcquisitionCapabilities.Measurements,
                AcquisitionCapabilities.VisionDefects,
                AcquisitionCapabilities.EncoderTelemetry,
                AcquisitionCapabilities.Health,
                AcquisitionCapabilities.SequenceTracking,
                AcquisitionCapabilities.DroppedFrameDetection,
                AcquisitionCapabilities.BoundedBuffering,
                AcquisitionCapabilities.IndustrialHardwareIdentity,
                AcquisitionCapabilities.ProfileFidelity,
                AcquisitionCapabilities.CameraHealthEvents,
                AcquisitionCapabilities.RawCaptureReferences,
                AcquisitionCapabilities.EdgeBackpressure
            },
            ImplementationNotes: "Blocked until SICK 3D Stream SDK/GenIStream and physical cameras are available for Edge contract and hardware validation. Must not emit simulator data in ProductionMode."),
        new AcquisitionSourceDescriptor(
            "sick-ruler3120",
            "Future SICK Ruler3120/Ruler3000 line-scan/3D vision acquisition adapter",
            AcquisitionSourceKind.SickRuler3120,
            IsSimulator: false,
            IsImplemented: false,
            Capabilities: new[]
            {
                AcquisitionCapabilities.Measurements,
                AcquisitionCapabilities.EncoderTelemetry,
                AcquisitionCapabilities.Health,
                AcquisitionCapabilities.SequenceTracking,
                AcquisitionCapabilities.DroppedFrameDetection,
                AcquisitionCapabilities.BoundedBuffering,
                AcquisitionCapabilities.IndustrialHardwareIdentity,
                AcquisitionCapabilities.ProfileFidelity
            },
            ImplementationNotes: "Descriptor only. Requires real SICK/GenICam SDK, SICK 3D Stream SDK / GenIStream / GenTL, camera configuration, trigger timing, calibration, and production hardware validation before implementation."),
        new AcquisitionSourceDescriptor(
            "sick-inspector83x",
            "Future SICK Inspector83x result adapter",
            AcquisitionSourceKind.SickInspector83x,
            IsSimulator: false,
            IsImplemented: false,
            Capabilities: new[]
            {
                AcquisitionCapabilities.VisionDefects,
                AcquisitionCapabilities.EncoderTelemetry,
                AcquisitionCapabilities.Health,
                AcquisitionCapabilities.SequenceTracking,
                AcquisitionCapabilities.IndustrialHardwareIdentity
            },
            ImplementationNotes: "Descriptor only. Requires selected SICK Inspector83x result protocol, encoder synchronization and VIS timeout validation."),
        new AcquisitionSourceDescriptor(
            "generic-genicam",
            "Future generic GenICam acquisition adapter",
            AcquisitionSourceKind.GenICam,
            IsSimulator: false,
            IsImplemented: false,
            Capabilities: new[]
            {
                AcquisitionCapabilities.Measurements,
                AcquisitionCapabilities.VisionDefects,
                AcquisitionCapabilities.Health,
                AcquisitionCapabilities.SequenceTracking,
                AcquisitionCapabilities.DroppedFrameDetection,
                AcquisitionCapabilities.BoundedBuffering
            },
            ImplementationNotes: "Descriptor only. Generic GenICam must not replace the vendor SICK path unless approved after validation.")
    };
}

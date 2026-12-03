using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionPhase5StabilityTests
{
    [Fact]
    public void Phase5_EdgeAddsReconnectSupervisorBackpressureDeadLetterAndRawRingBufferQuota()
    {
        var root = RepoRoot();
        var edgeRoot = Path.Combine(root, "edge", "Bakery.Acquisition.Edge");
        var allCode = string.Join("\n", Directory.EnumerateFiles(edgeRoot, "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));

        Assert.Contains("EdgeDeviceStreamSupervisor", allCode);
        Assert.Contains("ComputeReconnectDelay", allCode);
        Assert.Contains("MaxConsecutiveReadFailuresBeforeFault", allCode);
        Assert.Contains("Channel.CreateBounded", allCode);
        Assert.Contains("DeadLetterAsync", allCode);
        Assert.Contains("edge-deadletter", allCode);
        Assert.Contains("EnforceQuotaAsync", allCode);
        Assert.Contains("RawRingBufferSnapshot", allCode);
        Assert.Contains("EDGE_NVME_RING", allCode);
    }

    [Fact]
    public void Phase5_EdgeExposesMetricsAndAlarmsRequiredBySpecification()
    {
        var root = RepoRoot();
        var edgeRoot = Path.Combine(root, "edge", "Bakery.Acquisition.Edge");
        var allCode = string.Join("\n", Directory.EnumerateFiles(edgeRoot, "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        var program = File.ReadAllText(Path.Combine(edgeRoot, "Program.cs"));

        foreach (var required in new[]
        {
            "camera_connected",
            "camera_state",
            "camera_profile_rate_hz",
            "camera_read_frame_buffers_total",
            "camera_read_profiles_total",
            "camera_valid_profiles_total",
            "camera_dropped_frames_total",
            "camera_missed_triggers_total",
            "camera_resend_packets_total",
            "camera_last_event_age_seconds",
            "encoder_position_mm",
            "encoder_speed_mps",
            "acquisition_edge_backlog_count"
        })
        {
            Assert.Contains(required, allCode);
        }

        foreach (var alarm in new[]
        {
            "DROPPED_FRAMES",
            "MISSED_TRIGGERS",
            "NO_PROFILES_WHILE_ENCODER_MOVING",
            "EDGE_BACKLOG_HIGH",
            "VIS_RESULT_MISSING",
            "RAW_RING_BUFFER_CRITICAL"
        })
        {
            Assert.Contains(alarm, allCode);
        }

        Assert.Contains("/api/edge/alarms", program);
        Assert.Contains("/api/edge/deadletters", program);
        Assert.Contains("/api/edge/raw-ring-buffer", program);
    }

    [Fact]
    public void Phase5_DocumentationIncludesHilChecklistAndDoesNotClaimSdkCompletion()
    {
        var root = RepoRoot();
        var delivery = File.ReadAllText(Path.Combine(root, "docs", "INDUSTRIAL_CAMERA_ACQUISITION_PHASE5_DELIVERY.md"));
        var checklist = File.ReadAllText(Path.Combine(root, "docs", "validation", "INDUSTRIAL_CAMERA_ACQUISITION_PHASE5_HIL_CHECKLIST.md"));

        Assert.Contains("does not mark SICK Ruler or Inspector83x adapters as complete", delivery);
        Assert.Contains("SICK 3D Stream SDK", delivery);
        Assert.Contains("Power cycle camera during idle", checklist);
        Assert.Contains("Unplug Ruler during run", checklist);
        Assert.Contains("Encoder noise / missed trigger", checklist);
        Assert.Contains("DB slow / backend unavailable", checklist);
        Assert.Contains("VIS result timeout", checklist);
        Assert.Contains("Do not mark a real adapter complete from simulator evidence", checklist);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "backend")) && Directory.Exists(Path.Combine(dir.FullName, "docs")))
                return dir.FullName;
            dir = dir.Parent;
        }

        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current != null)
        {
            if (Directory.Exists(Path.Combine(current.FullName, "backend")) && Directory.Exists(Path.Combine(current.FullName, "docs")))
                return current.FullName;
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}

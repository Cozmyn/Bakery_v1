using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionSchemaTests
{
    [Fact]
    public void IndustrialCameraMigration_AddsRequiredTablesAndColumns()
    {
        var root = RepoRoot();
        var migration = Path.Combine(root, "backend", "Database", "Migrations", "20260603_000019_industrial_camera_acquisition.sql");
        var rollback = Path.Combine(root, "backend", "Database", "Rollbacks", "20260603_000019_industrial_camera_acquisition.rollback.sql");

        Assert.True(File.Exists(migration), "Industrial camera acquisition migration is missing.");
        Assert.True(File.Exists(rollback), "Industrial camera acquisition rollback is missing.");

        var sql = File.ReadAllText(migration);
        foreach (var table in new[]
        {
            "IndustrialDevices",
            "EncoderDevices",
            "CameraConfigurationSnapshots",
            "CameraHealthEvents",
            "PieceAcquisitionMetrics",
            "RawCaptureReferences",
            "LineCameraOffsets"
        })
        {
            Assert.Contains($"CREATE TABLE IF NOT EXISTS \"{table}\"", sql);
        }

        foreach (var column in new[]
        {
            "ReadFrameBufferCount",
            "ReadProfileCount",
            "ExpectedProfileCount",
            "ValidProfileCount",
            "InvalidProfileCount",
            "MissingProfileCount",
            "TargetYStepMm",
            "EffectiveYStepMm",
            "ProfileFidelityPct",
            "ActualOverExpectedPct",
            "DetailFidelityGrade",
            "DroppedFrameCount",
            "MissedTriggerCount",
            "QualityFlagsJson"
        })
        {
            Assert.Contains($"\"{column}\"", sql);
        }

        Assert.Contains("UX_PieceAcquisitionMetrics_Run_Piece_Device", sql);
        Assert.Contains("EDGE_NVME_RING", sql);
    }

    [Fact]
    public void DeviceKeys_AreExactlyTheFourPhysicalAcquisitionPoints()
    {
        Assert.Equal(
            new[] { "P1_RULER", "P2_RULER", "P3_RULER", "VIS_INSPECTOR" },
            IndustrialDeviceKeys.All.OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "backend", "Database", "Migrations")))
                return dir.FullName;
            dir = dir.Parent;
        }

        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current != null)
        {
            if (Directory.Exists(Path.Combine(current.FullName, "backend", "Database", "Migrations")))
                return current.FullName;
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing backend/Database/Migrations.");
    }
}

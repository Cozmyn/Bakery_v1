using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionPhase6SatReadinessTests
{
    [Fact]
    public void Phase6_AddsSatEvidenceMigrationModelAndRollback()
    {
        var root = RepoRoot();
        var model = File.ReadAllText(Path.Combine(root, "backend", "Models", "IndustrialAcquisitionSatEvidence.cs"));
        var db = File.ReadAllText(Path.Combine(root, "backend", "Data", "AppDbContext.cs"));
        var migration = File.ReadAllText(Path.Combine(root, "backend", "Database", "Migrations", "20260603_000021_industrial_acquisition_sat_readiness.sql"));
        var rollback = File.ReadAllText(Path.Combine(root, "backend", "Database", "Rollbacks", "20260603_000021_industrial_acquisition_sat_readiness.rollback.sql"));

        Assert.Contains("IndustrialAcquisitionSatEvidence", model);
        Assert.Contains("DurationHours", model);
        Assert.Contains("BeltSpeedMps", model);
        Assert.Contains("MinimumProfileFidelityPct", model);
        Assert.Contains("EvidenceUri", model);
        Assert.Contains("IndustrialAcquisitionSatEvidences", db);
        Assert.Contains("CREATE TABLE IF NOT EXISTS \"IndustrialAcquisitionSatEvidences\"", migration);
        Assert.Contains("CK_IndustrialAcquisitionSatEvidence_Status", migration);
        Assert.Contains("DROP TABLE IF EXISTS \"IndustrialAcquisitionSatEvidences\"", rollback);
    }

    [Fact]
    public void Phase6_BackendExposesPilotReadinessApisAndEvidenceGates()
    {
        var root = RepoRoot();
        var service = File.ReadAllText(Path.Combine(root, "backend", "Services", "Acquisition", "IndustrialAcquisitionPilotReadinessService.cs"));
        var controller = File.ReadAllText(Path.Combine(root, "backend", "Controllers", "IndustrialAcquisitionPilotReadinessController.cs"));
        var program = File.ReadAllText(Path.Combine(root, "backend", "Program.cs"));

        Assert.Contains("IndustrialAcquisitionPilotReadinessService", service);
        Assert.Contains("PRODUCTION_SIMULATOR_GUARD", service);
        Assert.Contains("ALL_FOUR_DEVICES_ACTIVE", service);
        Assert.Contains("PROFILE_FIDELITY_98_PCT", service);
        Assert.Contains("SAT_8_HOUR_3_MPS", service);
        Assert.Contains("PER_DEVICE_HARDWARE_VALIDATION", service);
        Assert.Contains("FAILURE_SCENARIO_HIL_TESTS", service);
        Assert.Contains("READY_FOR_INDUSTRIAL_PILOT", service);
        Assert.Contains("[Route(\"acquisition/pilot-readiness\")]", controller);
        Assert.Contains("[HttpPost(\"evidence\")]", controller);
        Assert.Contains("Authorize(Policy = \"AdminOnly\")", controller);
        Assert.Contains("AddScoped<IndustrialAcquisitionPilotReadinessService>", program);
    }

    [Fact]
    public void Phase6_EdgeExposesPilotReadinessEndpointWithoutClaimingHardwareCompletion()
    {
        var root = RepoRoot();
        var program = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Program.cs"));

        Assert.Contains("/api/edge/pilot-readiness", program);
        Assert.Contains("ALL_DEVICES_REAL_HARDWARE", program);
        Assert.Contains("NO_EDGE_BLOCKERS", program);
        Assert.Contains("RejectSimulatorMeasurements", program);
        Assert.Contains("EDGE_READY_FOR_SAT", program);
    }

    [Fact]
    public void Phase6_DocumentationIncludesSatRunbookRollbackAndOpenBlockers()
    {
        var root = RepoRoot();
        var delivery = File.ReadAllText(Path.Combine(root, "docs", "INDUSTRIAL_CAMERA_ACQUISITION_PHASE6_DELIVERY.md"));
        var sat = File.ReadAllText(Path.Combine(root, "docs", "validation", "INDUSTRIAL_CAMERA_ACQUISITION_PHASE6_SAT_PACKAGE.md"));
        var runbook = File.ReadAllText(Path.Combine(root, "docs", "INDUSTRIAL_CAMERA_ACQUISITION_PILOT_RUNBOOK.md"));
        var rollback = File.ReadAllText(Path.Combine(root, "docs", "INDUSTRIAL_CAMERA_ACQUISITION_DEPLOYMENT_ROLLBACK.md"));
        var final = File.ReadAllText(Path.Combine(root, "docs", "INDUSTRIAL_CAMERA_ACQUISITION_FINAL_RELEASE_EVIDENCE.md"));

        Assert.Contains("8-hour SAT run", sat);
        Assert.Contains("3 m/s", sat);
        Assert.Contains("HIL_POWER_CYCLE", sat);
        Assert.Contains("HIL_VIS_TIMEOUT", sat);
        Assert.Contains("READY_FOR_INDUSTRIAL_PILOT", delivery);
        Assert.Contains("Simulator source in production blocks production analysis", runbook);
        Assert.Contains("Do not switch production to simulator as a fallback", rollback);
        Assert.Contains("Open blockers", final);
        Assert.Contains("cannot be completed in this sandbox", final);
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

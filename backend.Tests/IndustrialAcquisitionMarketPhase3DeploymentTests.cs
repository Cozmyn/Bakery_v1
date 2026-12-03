using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionMarketPhase3DeploymentTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
    private static string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));

    [Fact]
    public void MarketPhase3Migration_CreatesFactHypertablesWithoutBreakingOperationalTables()
    {
        var sql = Read("backend/Database/Migrations/20260605_000023_market_acquisition_timeseries_observability.sql");
        Assert.Contains("IndustrialCameraHealthFacts", sql);
        Assert.Contains("IndustrialPieceAcquisitionMetricFacts", sql);
        Assert.Contains("TRG_CameraHealthEvents_ToFacts", sql);
        Assert.Contains("TRG_PieceAcquisitionMetrics_ToFacts", sql);
        Assert.Contains("create_hypertable", sql);
        Assert.DoesNotContain("DROP CONSTRAINT \"UX_PieceAcquisitionMetrics_Run_Piece_Device\"", sql);
    }

    [Fact]
    public void MarketReadinessEndpoints_AreImplementedOnBackendAndEdge()
    {
        var backendController = Read("backend/Controllers/IndustrialAcquisitionMarketReadinessController.cs");
        var backendService = Read("backend/Services/Acquisition/IndustrialAcquisitionMarketReadinessService.cs");
        var edgeService = Read("edge/Bakery.Acquisition.Edge/Services/EdgeMarketReadinessService.cs");
        var edgeProgram = Read("edge/Bakery.Acquisition.Edge/Program.cs");

        Assert.Contains("Route(\"acquisition/market-readiness\")", backendController);
        Assert.Contains("MARKET_24H_ENDURANCE_RUN", backendService);
        Assert.Contains("TIMESERIES_STORAGE_LIFECYCLE", backendService);
        Assert.Contains("ACTIVE_RULER_BELT_BASELINES", backendService);
        Assert.Contains("EDGE_PRODUCTION_FAIL_CLOSED", edgeService);
        Assert.Contains("/api/edge/market-readiness", edgeProgram);
    }

    [Fact]
    public void ObservabilityAndReleaseScripts_ArePackagedForMarketDeployment()
    {
        var required = new[]
        {
            "infra/grafana/dashboards/bakery-acquisition-market-dashboard.json",
            "infra/prometheus/rules/bakery-acquisition-market-alerts.yml",
            "scripts/windows/validate_edge_hardware.ps1",
            "scripts/windows/configure_edge_host.ps1",
            "scripts/load/acquisition_ingest_load_test.py",
            "scripts/ops/acquisition_market_preflight.sh",
            "scripts/ops/acquisition_endurance_24h.sh",
            "scripts/release/generate_market_release_manifest.sh",
            "docs/INDUSTRIAL_ACQUISITION_MARKET_PHASE3_DELIVERY.md",
            "docs/INDUSTRIAL_ACQUISITION_MARKET_DEPLOYMENT_ACCEPTANCE.md"
        };

        foreach (var relative in required)
        {
            Assert.True(File.Exists(Path.Combine(Root, relative)), $"Missing market deployment asset: {relative}");
        }
    }
}

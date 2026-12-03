using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionMarketPhase1HardeningTests
{
    [Fact]
    public void EdgeIngestUsesDedicatedMachinePolicyNotAdminOnly()
    {
        var root = RepoRoot();
        var controller = File.ReadAllText(Path.Combine(root, "backend", "Controllers", "AcquisitionIngestController.cs"));
        var program = File.ReadAllText(Path.Combine(root, "backend", "Program.cs"));
        var auth = File.ReadAllText(Path.Combine(root, "backend", "Services", "EdgeApiKeyAuthentication.cs"));

        Assert.Contains("EdgeIngest", controller);
        Assert.DoesNotContain("[Authorize(Policy = \"AdminOnly\")]\n    public async Task<IActionResult> Batch", controller);
        Assert.Contains("AddScheme<EdgeApiKeyAuthenticationOptions, EdgeApiKeyAuthenticationHandler>", program);
        Assert.Contains("access_token", program);
        Assert.Contains("/live/hub", program);
        Assert.Contains("RequireClaim(\"scope\", \"edge.ingest\")", program);
        Assert.Contains("CryptographicOperations.FixedTimeEquals", auth);
    }

    [Fact]
    public void SignalRFrontendIsPrimaryLiveTransport()
    {
        var root = RepoRoot();
        var pkg = File.ReadAllText(Path.Combine(root, "frontend", "package.json"));
        var live = File.ReadAllText(Path.Combine(root, "frontend", "src", "pages", "live.tsx"));
        var signalR = File.ReadAllText(Path.Combine(root, "frontend", "src", "pages", "liveSignalR.ts"));
        var hub = File.ReadAllText(Path.Combine(root, "backend", "Hubs", "LiveHub.cs"));

        Assert.Contains("@microsoft/signalr", pkg);
        Assert.Contains("buildLiveSignalRConnection", live);
        Assert.Contains("conn.on('liveEvent'", live);
        Assert.Contains("/live/hub", signalR);
        Assert.Contains("market-ready frontend uses", hub);
        Assert.DoesNotContain("startStream(url", live);
    }

    [Fact]
    public void Phase8QualityCalculatorIsSeparatedAndTestable()
    {
        var root = RepoRoot();
        var store = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Services", "Calibration3DPreviewStore.cs"));
        var segmenter = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Services", "RulerPieceSegmentationService.cs"));
        var quality = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Services", "RulerDetailQualityCalculator.cs"));
        var tests = File.ReadAllText(Path.Combine(root, "backend.Tests", "IndustrialAcquisitionPhase8DetailQualityTests.cs"));

        Assert.Contains("ResetRulerSnapshots", store);
        Assert.DoesNotContain("public sealed class RulerPieceSegmentationService", store);
        Assert.Contains("public sealed class RulerPieceSegmentationService", segmenter);
        Assert.Contains("public static class RulerDetailQualityCalculator", quality);
        Assert.Contains("DetailQuality_AtRequestedHalfMillimeterScoresOneHundred", tests);
        Assert.Contains("SplitByProfileGaps_HandlesLongProfileIndexes", tests);
    }

    [Fact]
    public void DeploymentModesAndCiGatesIncludeEdgeAndSecretChecks()
    {
        var root = RepoRoot();
        var edgeDockerfile = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Dockerfile"));
        var edgeSimCompose = File.ReadAllText(Path.Combine(root, "docker-compose.edge-sim.yml"));
        var ci = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var defaults = File.ReadAllText(Path.Combine(root, "scripts", "ci", "check_no_production_defaults.sh"));
        var install = File.ReadAllText(Path.Combine(root, "scripts", "windows", "install_edge_service.ps1"));

        Assert.Contains("Simulator/non-hardware Edge container", edgeDockerfile);
        Assert.Contains("profiles: [\"edge-sim\"]", edgeSimCompose);
        Assert.Contains("Build Edge service", ci);
        Assert.Contains("Build Edge simulator image", ci);
        Assert.Contains("EDGE_INGEST_API_KEY", defaults);
        Assert.Contains("New-Service", install);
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

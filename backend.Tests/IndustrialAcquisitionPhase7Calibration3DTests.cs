using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionPhase7Calibration3DTests
{
    [Fact]
    public void Phase7_EdgeAddsDisabledByDefaultAdmin3DPreviewAndPieceSegmentation()
    {
        var root = RepoRoot();
        var contracts = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Contracts", "EdgeContracts.cs"));
        var store = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Services", "Calibration3DPreviewStore.cs"));
        var segmenter = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Services", "RulerPieceSegmentationService.cs"));
        var program = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Program.cs"));
        var options = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Configuration", "EdgeAcquisitionOptions.cs"));

        Assert.Contains("RulerProfilePointSample", contracts);
        Assert.Contains("Calibration3DPreviewSnapshot", contracts);
        Assert.Contains("IsLineComplete", contracts);
        Assert.Contains("if (!_enabled || _paused", store);
        Assert.Contains("WAITING_FOR_SDK_PREVIEW_SAMPLES", store);
        Assert.Contains("No fake 3D data is generated", store);
        Assert.Contains("MinPieceHeightMm", options);
        Assert.Contains("10.0m", options);
        Assert.Contains("RulerPieceCandidate", segmenter);
        Assert.Contains("/api/edge/calibration-3d/disable", program);
        Assert.Contains("/api/edge/calibration-3d/request-next-line", program);
    }

    [Fact]
    public void Phase7_BackendAndFrontendExposeAdminOnlyNonLivePreviewControls()
    {
        var root = RepoRoot();
        var controller = File.ReadAllText(Path.Combine(root, "backend", "Controllers", "IndustrialCalibration3DController.cs"));
        var client = File.ReadAllText(Path.Combine(root, "backend", "Services", "Acquisition", "EdgeAcquisitionClient.cs"));
        var page = File.ReadAllText(Path.Combine(root, "frontend", "src", "pages", "acquisition.tsx"));
        var api = File.ReadAllText(Path.Combine(root, "frontend", "src", "components", "api.ts"));

        Assert.Contains("[Authorize(Policy = \"AdminOnly\")]", controller);
        Assert.Contains("acquisition/calibration-3d", controller);
        Assert.Contains("SendCalibration3DCommandAsync", client);
        Assert.Contains("getCalibration3DPreviewState", api);
        Assert.Contains("getCalibration3DPreviewSnapshot", api);
        Assert.Contains("sendCalibration3DPreviewCommand", api);
        Assert.Contains("Admin 3D calibration preview", page);
        Assert.Contains("role !== 'Admin'", page);
        Assert.Contains("Pause current view", page);
        Assert.Contains("Take next full line", page);
        Assert.Contains("Zoom in", page);
        Assert.Contains("Show all axes", page);
        Assert.DoesNotContain("navigator.mediaDevices", page);
        Assert.DoesNotContain("getUserMedia", page);
    }


    [Fact]
    public void Phase8_Calibration3DPreviewAddsPerPieceFrameAndDetailQualityMetrics()
    {
        var root = RepoRoot();
        var contracts = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Contracts", "EdgeContracts.cs"));
        var store = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Services", "Calibration3DPreviewStore.cs"));
        var segmenter = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Services", "RulerPieceSegmentationService.cs"));
        var quality = File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "Services", "RulerDetailQualityCalculator.cs"));
        var page = File.ReadAllText(Path.Combine(root, "frontend", "src", "pages", "acquisition.tsx"));
        var api = File.ReadAllText(Path.Combine(root, "frontend", "src", "components", "api.ts"));

        Assert.Contains("ReadFrameBufferCount", contracts);
        Assert.Contains("ReadProfileCount", contracts);
        Assert.Contains("RequestedDetailMm", contracts);
        Assert.Contains("DetailQualityMm", contracts);
        Assert.Contains("DetailQualityScorePct", contracts);
        Assert.Contains("MeetsRequestedDetail", contracts);
        Assert.Contains("CountOverlappingFrameBuffers", segmenter);
        Assert.Contains("ComputeDetailQualityMm", quality);
        Assert.Contains("requestedDetailMm", segmenter);
        Assert.Contains("Frames / piece", page);
        Assert.Contains("Quality mm", page);
        Assert.Contains("Quality score", page);
        Assert.Contains("readFrameBufferCount", api);
        Assert.Contains("detailQualityScorePct", api);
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

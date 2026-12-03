using Xunit;

namespace Bakery.Api.Tests;

public class EdgeAcquisitionServiceSkeletonTests
{
    [Fact]
    public void EdgeProject_ContainsFailClosedSdkAndHardwareBlockerContracts()
    {
        var root = RepoRoot();
        var edgeRoot = Path.Combine(root, "edge", "Bakery.Acquisition.Edge");
        Assert.True(Directory.Exists(edgeRoot), "Phase 2 must add the Bakery.Acquisition.Edge project.");
        Assert.True(File.Exists(Path.Combine(edgeRoot, "Bakery.Acquisition.Edge.csproj")));

        var allCode = string.Join("\n", Directory.EnumerateFiles(edgeRoot, "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains("ISickGenIStreamApi", allCode);
        Assert.Contains("MissingSickGenIStreamApi", allCode);
        Assert.Contains("IInspector83xTransport", allCode);
        Assert.Contains("MissingInspector83xTransport", allCode);
        Assert.Contains("HardwareDependencyMissingException", allCode);
        Assert.Contains("SICK_GENISTREAM_SDK_MISSING", allCode);
        Assert.Contains("INSPECTOR83X_PROTOCOL_MISSING", allCode);
        Assert.Contains("ProductionMode", allCode);
        Assert.Contains("simulator fallback is forbidden", allCode);
    }

    [Fact]
    public void EdgeProject_DoesNotContainRawGvspDecoderOrFakeHardwareCounts()
    {
        var root = RepoRoot();
        var edgeRoot = Path.Combine(root, "edge", "Bakery.Acquisition.Edge");
        var allCode = string.Join("\n", Directory.EnumerateFiles(edgeRoot, "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));

        Assert.DoesNotContain("raw gvsp", allCode, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GVSP", allCode, StringComparison.Ordinal);
        Assert.DoesNotContain("fake serial", allCode, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ReadProfileCount = 6000", allCode, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ReadFrameBufferCount = 1", allCode, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EdgeConfiguration_DefinesFourPhysicalDevicesAndRawRingBuffer()
    {
        var root = RepoRoot();
        var appsettings = Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "appsettings.json");
        Assert.True(File.Exists(appsettings), "Edge appsettings.json is missing.");
        var json = File.ReadAllText(appsettings);

        foreach (var deviceKey in new[] { "P1_RULER", "P2_RULER", "P3_RULER", "VIS_INSPECTOR" })
        {
            Assert.Contains(deviceKey, json);
        }

        Assert.Contains("GigE Vision/GenICam/GenIStream", json);
        Assert.Contains("EDGE", File.ReadAllText(Path.Combine(root, "edge", "Bakery.Acquisition.Edge", "README.md")), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("RawRingBuffer", json);
        Assert.Contains("RejectSimulatorMeasurements", json);
        Assert.Contains("Backend", json);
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

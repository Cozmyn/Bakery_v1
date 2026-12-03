using Xunit;

namespace Bakery.Api.Tests;

public class IndustrialAcquisitionIngestPipelineTests
{
    [Fact]
    public void Phase3_BackendIngestPipelineFiles_ExistAndUseBoundedQueue()
    {
        var root = RepoRoot();
        var contracts = File.ReadAllText(Path.Combine(root, "backend", "Services", "Acquisition", "AcquisitionIngestContracts.cs"));
        var writer = File.ReadAllText(Path.Combine(root, "backend", "Services", "Acquisition", "AcquisitionIngestWriter.cs"));
        var controller = File.ReadAllText(Path.Combine(root, "backend", "Controllers", "AcquisitionIngestController.cs"));

        Assert.Contains("IndustrialAcquisitionIngestRequest", contracts);
        Assert.Contains("PieceAcquisitionMetricIngestDto", contracts);
        Assert.Contains("CameraHealthIngestDto", contracts);
        Assert.Contains("Channel.CreateBounded", writer);
        Assert.Contains("ProductionMode rejects simulator ingest", writer);
        Assert.Contains("WriteDeadLetterAsync", writer);
        Assert.Contains("[Route(\"acquisition/ingest\")]", controller);
        Assert.Contains("return Ok(result)", controller);
        Assert.Contains("Status503ServiceUnavailable", controller);
        Assert.Contains("completion.Task.WaitAsync", writer);
        Assert.Contains("pending.Persisted.TrySetResult(true)", writer);
    }

    [Fact]
    public void Phase3_ReadApis_ExposeRequiredIndustrialAcquisitionEndpoints()
    {
        var root = RepoRoot();
        var devicesController = File.ReadAllText(Path.Combine(root, "backend", "Controllers", "IndustrialDevicesController.cs"));
        var encodersController = File.ReadAllText(Path.Combine(root, "backend", "Controllers", "IndustrialEncodersController.cs"));
        var metricsController = File.ReadAllText(Path.Combine(root, "backend", "Controllers", "PieceAcquisitionMetricsController.cs"));

        foreach (var fragment in new[]
        {
            "[Route(\"acquisition/devices\")]",
            "{deviceKey}/health",
            "{deviceKey}/config",
            "{deviceKey}/connect",
            "{deviceKey}/disconnect",
            "{deviceKey}/start",
            "{deviceKey}/stop",
            "{deviceKey}/apply-config",
            "Authorize(Policy = \"AdminOnly\")"
        })
        {
            Assert.Contains(fragment, devicesController);
        }

        Assert.Contains("[Route(\"acquisition/encoders\")]", encodersController);
        Assert.Contains("{encoderKey}/health", encodersController);
        Assert.Contains("pieces/{pieceUid}/acquisition-metrics", metricsController);
        Assert.Contains("runs/{runId:guid}/acquisition-fidelity-summary", metricsController);
    }

    [Fact]
    public void Phase3_Migration_AddsDeadLetterAndIdempotencyIndexes()
    {
        var root = RepoRoot();
        var migration = File.ReadAllText(Path.Combine(root, "backend", "Database", "Migrations", "20260603_000020_industrial_acquisition_ingest_pipeline.sql"));
        var rollback = File.ReadAllText(Path.Combine(root, "backend", "Database", "Rollbacks", "20260603_000020_industrial_acquisition_ingest_pipeline.rollback.sql"));

        Assert.Contains("CREATE TABLE IF NOT EXISTS \"AcquisitionIngestDeadLetters\"", migration);
        Assert.Contains("UX_MeasurementEvents_Run_Device_AcquisitionSequence", migration);
        Assert.Contains("UX_VisualDefectEvents_Run_Device_InspectionSequence", migration);
        Assert.Contains("UX_EncoderEvents_Run_Encoder_Sequence", migration);
        Assert.Contains("UX_RawCaptureReferences_Run_Piece_Device_ObjectKey", migration);
        Assert.Contains("DROP TABLE IF EXISTS \"AcquisitionIngestDeadLetters\"", rollback);
    }

    [Fact]
    public void Phase3_Program_RegistersIngestWriterEdgeClientQueryServiceAndReadiness()
    {
        var root = RepoRoot();
        var program = File.ReadAllText(Path.Combine(root, "backend", "Program.cs"));
        var health = File.ReadAllText(Path.Combine(root, "backend", "Services", "HealthChecks.cs"));

        Assert.Contains("AddSingleton<AcquisitionIngestWriter>", program);
        Assert.Contains("AddScoped<AcquisitionIngestRepository>", program);
        Assert.Contains("AddScoped<IndustrialAcquisitionQueryService>", program);
        Assert.Contains("AddHttpClient<EdgeAcquisitionClient>", program);
        Assert.Contains("AddHostedService<AcquisitionIngestBackgroundService>", program);
        Assert.Contains("AcquisitionIngestReadinessHealthCheck", program);
        Assert.Contains("queueDepth", health);
        Assert.Contains("deadLetteredBatches", health);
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

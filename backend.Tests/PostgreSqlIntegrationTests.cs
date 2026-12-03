using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Bakery.Api.Tests;

public class PostgreSqlIntegrationTests
{
    [Fact]
    public void CanonicalMigrationInventory_HasRollbacksAndNoLegacyRunnableSql()
    {
        var root = FindRepositoryRoot();
        var canonicalMigrations = Path.Combine(root, "backend", "Database", "Migrations");
        var canonicalRollbacks = Path.Combine(root, "backend", "Database", "Rollbacks");
        var legacyMigrations = Path.Combine(root, "db", "migrations");
        var legacyRollbacks = Path.Combine(root, "db", "rollbacks");

        Assert.True(Directory.Exists(canonicalMigrations));
        Assert.True(Directory.Exists(canonicalRollbacks));
        Assert.Empty(Directory.Exists(legacyMigrations) ? Directory.EnumerateFiles(legacyMigrations, "*.sql") : Array.Empty<string>());
        Assert.Empty(Directory.Exists(legacyRollbacks) ? Directory.EnumerateFiles(legacyRollbacks, "*.sql") : Array.Empty<string>());

        var migrationIds = Directory.EnumerateFiles(canonicalMigrations, "*.sql")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(x => x is not null && !x.EndsWith("_baseline_schema", StringComparison.OrdinalIgnoreCase))
            .Select(x => x!)
            .ToList();

        Assert.NotEmpty(migrationIds);
        foreach (var migrationId in migrationIds)
        {
            Assert.True(File.Exists(Path.Combine(canonicalRollbacks, migrationId + ".rollback.sql")), $"Missing rollback for {migrationId}");
        }
    }

    [Fact]
    public async Task PostgreSql_MigrationsJsonbAndActiveDeviationDedupe_WhenConnectionIsProvided()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("BAKERY_TEST_POSTGRES_CONNECTION")
            ?? Environment.GetEnvironmentVariable("BAKERY_PG_TEST_CONNECTION")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__Db");

        if (string.IsNullOrWhiteSpace(baseConnectionString))
        {
            // Local developer machines and this execution environment may not provide PostgreSQL.
            // The CI workflow sets ConnectionStrings__Db, so this becomes a real integration test there.
            return;
        }

        var database = "bakery_it_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(baseConnectionString);
        await admin.OpenAsync();
        await using (var create = admin.CreateCommand())
        {
            create.CommandText = $"CREATE DATABASE \"{database}\";";
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = database, SearchPath = "public", Pooling = false };
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(builder.ConnectionString)
                .Options;

            await using var db = new AppDbContext(options);
            var cfg = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DatabaseMigrations:Mode"] = "ApplyAndExit",
                    ["DatabaseMigrations:RunOnStartup"] = "true",
                    ["DatabaseMigrations:MigrationsPath"] = Path.Combine(FindRepositoryRoot(), "backend", "Database", "Migrations"),
                    ["DatabaseMigrations:AdvisoryLockKey"] = "bakery-ai-advisor-test-" + database
                })
                .Build();

            await DbMigrationService.ApplyAsync(db, cfg, new TestHostEnvironment(), NullLogger.Instance, forceApplyAndExitMode: true);

            await using var conn = new NpgsqlConnection(builder.ConnectionString);
            await conn.OpenAsync();
            await using (var hypertables = conn.CreateCommand())
            {
                hypertables.CommandText = @"SELECT COUNT(*) FROM timescaledb_information.hypertables
WHERE hypertable_schema = 'public' AND hypertable_name IN
('MeasurementEvents','VisualDefectEvents','EncoderEvents','OperatorEvents','LineTelemetryEvents','PackagingLoadEvents','PackagingWeightEvents','AnalyticsBuckets20');";
                Assert.Equal(8L, (long)(await hypertables.ExecuteScalarAsync() ?? 0L));
            }
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT data_type
FROM information_schema.columns
WHERE table_schema = current_schema()
  AND table_name = 'AI_RunFeatureSnapshots'
  AND column_name = 'QuantityBasisJson';";
                Assert.Equal("jsonb", (string?)await cmd.ExecuteScalarAsync());
            }

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT COUNT(*)
FROM pg_indexes
WHERE schemaname = current_schema()
  AND indexname = 'UX_AI_DeviationEvents_Active_DedupeKey'
  AND indexdef ILIKE '%WHERE%Open%Acknowledged%';";
                Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync() ?? 0L));
            }

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT COUNT(*)
FROM information_schema.views
WHERE table_schema = current_schema()
  AND table_name IN (
    'BI_AI_NoAdviceReasons',
    'BI_AI_RecommendationOutcomes',
    'BI_AI_CohortLossSummary',
    'BI_AI_DataQualityIssues',
    'BI_AI_ProcessTelemetryOutOfRange',
    'BI_AI_DiscardedDoughVirtualProductLoss',
    'BI_AI_DominantRootCauses',
    'BI_AI_DominantPriorities',
    'BI_AI_HistoricalLearningCohortLossSummary',
    'BI_AI_ProcessTelemetryOutOfRangeByStage',
    'BI_AI_NumericRecommendationOutcomes',
    'BI_AI_DominantRootCausePriority',
    'BI_AI_LlamaReasoningQuality'
  );";
                Assert.Equal(13L, (long)(await cmd.ExecuteScalarAsync() ?? 0L));
            }

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT data_type
FROM information_schema.columns
WHERE table_schema = current_schema()
  AND table_name = 'AI_CohortFeatureVectors'
  AND column_name = 'EvidenceJson';";
                Assert.Equal("jsonb", (string?)await cmd.ExecuteScalarAsync());
            }

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT COUNT(*)
FROM information_schema.tables
WHERE table_schema = current_schema()
  AND table_name IN (
    'AI_CohortFeatureVectors',
    'AI_ProductP1P2Matches',
    'AI_RowPositionFeatureVectors',
    'AI_MinuteProcessFeatureVectors',
    'AI_ProcessStageFeatureVectors',
    'AI_HistoricalSensitivityModels',
    'AI_NumericRecommendationCandidates',
    'AI_RecommendationSimulationResults',
    'AI_RecommendationVerificationResults',
    'AI_LlamaReasoningTraces',
    'AI_RecommendationOutcomeVerification'
  );";
                Assert.Equal(11L, (long)(await cmd.ExecuteScalarAsync() ?? 0L));
            }

            // The new receipt and event registry are ordinary tables: their
            // uniqueness is enforced even when a retransmitted timestamp changes.
            await using (var keys = conn.CreateCommand())
            {
                keys.CommandText = @"SELECT COUNT(*) FROM information_schema.tables
WHERE table_schema = 'public' AND table_name IN ('AcquisitionIngestReceipts','AcquisitionEventKeys');";
                Assert.Equal(2L, (long)(await keys.ExecuteScalarAsync() ?? 0L));
            }

            var productId = Guid.NewGuid();
            var runId = Guid.NewGuid();
            db.Products.Add(new Product { Id = productId, Code = "IT", Name = "Integration Test Bread", Source = "test" });
            db.Runs.Add(new Run { Id = runId, ProductId = productId, StartUtc = DateTime.UtcNow.AddMinutes(-30), Status = RunStatus.Running, Source = "test" });
            db.AIDeviationEvents.Add(NewDeviation(runId, productId, "active-dedupe-key"));
            await db.SaveChangesAsync();

            var measurement = new MeasurementEventIngestDto
            {
                RunId = runId, Point = (int)PointCode.P1, TsUtc = DateTime.UtcNow,
                DeviceKey = "P1_RULER", AcquisitionSequence = 12345, PieceSeqIndex = 12345,
                PieceUid = "integration-piece-12345", WidthMm = 40, LengthMm = 100, HeightMm = 20
            };
            var request = new IndustrialAcquisitionIngestRequest
            {
                BatchId = Guid.NewGuid(), EdgeNodeId = "integration-test", PublishedAtUtc = DateTime.UtcNow,
                Measurements = new[] { measurement, measurement with { TsUtc = measurement.TsUtc.AddMilliseconds(10) } }
            };
            var ingest = new AcquisitionIngestRepository(db, NullLogger<AcquisitionIngestRepository>.Instance);
            await ingest.WriteAsync(request, CancellationToken.None);
            await ingest.WriteAsync(request, CancellationToken.None);
            // Another batch and different timestamp, but the same physical sequence.
            var retransmission = request with
            {
                BatchId = Guid.NewGuid(),
                Measurements = new[] { measurement with { TsUtc = measurement.TsUtc.AddSeconds(1) } }
            };
            await using var otherDb = new AppDbContext(options);
            var otherIngest = new AcquisitionIngestRepository(otherDb, NullLogger<AcquisitionIngestRepository>.Instance);
            await otherIngest.WriteAsync(retransmission, CancellationToken.None);
            Assert.Equal(1, await db.MeasurementEvents.CountAsync(x => x.RunId == runId && x.DeviceKey == "P1_RULER" && x.AcquisitionSequence == 12345));
            await using (var receipt = conn.CreateCommand())
            {
                receipt.CommandText = @"SELECT COUNT(*) FROM ""AcquisitionIngestReceipts"" WHERE ""BatchId"" = @id";
                receipt.Parameters.AddWithValue("id", request.BatchId);
                Assert.Equal(1L, (long)(await receipt.ExecuteScalarAsync() ?? 0L));
            }

            var cohortId = Guid.NewGuid();
            db.AICohortFeatureVectors.Add(new AICohortFeatureVector
            {
                CohortId = cohortId,
                RunId = runId,
                ProductId = productId,
                P1StartUtc = DateTime.UtcNow.AddMinutes(-20),
                P1EndUtc = DateTime.UtcNow.AddMinutes(-10),
                P1Count = 1000,
                P2Count = 1000,
                P1ToP2MatchedCount = 1000,
                VISCount = 1000,
                P3Count = 950,
                ProductsPerBox = 5,
                ExpectedFullBoxCount = 190,
                RemainingLooseProducts = 0,
                LineModelConfidence = 95m,
                DataCompletenessScore = 95m,
                DataQualityStatus = "Approved",
                DecisionPolicyStatus = "AdvisoryOnlyHumanApprovalRequired",
                DecisionPriorityJson = "{\"dominant\":{\"code\":\"TEST\"}}",
                EvidenceJson = "{\"jsonb\":true,\"lineModel\":\"p1_anchored_10m_flow_v1\"}",
                Source = "postgres-integration-test"
            });
            await db.SaveChangesAsync();
            Assert.Contains("p1_anchored_10m_flow_v1", (await db.AICohortFeatureVectors.SingleAsync(x => x.CohortId == cohortId)).EvidenceJson);

            var candidateId = Guid.NewGuid();
            db.AINumericRecommendationCandidates.Add(new AINumericRecommendationCandidate
            {
                Id = candidateId,
                CohortId = cohortId,
                ProductId = productId,
                RecommendationType = "do-not-change recommendation",
                ParameterCode = "POSTGRES_TEST",
                HistoricalSampleSize = 0,
                Confidence = 0m,
                Status = "Blocked",
                BlockedReason = "test",
                AdvisoryOnly = true,
                HumanApprovalRequired = true,
                Source = "postgres-integration-test"
            });
            db.AIRecommendationVerificationResults.Add(new AIRecommendationVerificationResult
            {
                RecommendationCandidateId = candidateId,
                BaselineCohortId = cohortId,
                VerificationStatus = "PendingHumanApproval",
                VerificationJson = "{\"persisted\":true}",
                Source = "postgres-integration-test"
            });
            var traceId = Guid.NewGuid();
            db.AILlamaReasoningTraces.Add(new AILlamaReasoningTrace
            {
                Id = traceId,
                CohortId = cohortId,
                RecommendationCandidateId = candidateId,
                LlamaEnabled = false,
                FallbackUsed = true,
                Provider = "DeterministicOnly",
                ValidationStatus = "DeterministicFallback",
                SafetyStatus = "AdvisoryOnly",
                EvidencePacketJson = "{\"cohort\":true}",
                ParsedResponseJson = "{\"operatorSummary\":\"deterministic\"}",
                Source = "postgres-integration-test"
            });
            db.AIRecommendationOutcomeVerifications.Add(new AIRecommendationOutcomeVerification
            {
                RecommendationCandidateId = candidateId,
                AppliedByHuman = false,
                VerificationStartCohortId = cohortId,
                VerificationEndCohortId = cohortId,
                ExpectedMetricChangesJson = "{\"oee\":1.2}",
                ActualMetricChangesJson = "{\"oee\":0.9}",
                SuccessStatus = "PendingHumanAction",
                LlamaReasoningTraceId = traceId,
                Source = "postgres-integration-test"
            });
            await db.SaveChangesAsync();
            Assert.True(await db.AIRecommendationVerificationResults.AnyAsync(x => x.RecommendationCandidateId == candidateId));
            Assert.True(await db.AILlamaReasoningTraces.AnyAsync(x => x.Id == traceId && x.SafetyStatus == "AdvisoryOnly"));
            Assert.True(await db.AIRecommendationOutcomeVerifications.AnyAsync(x => x.RecommendationCandidateId == candidateId));

            db.AIDeviationEvents.Add(NewDeviation(runId, productId, "active-dedupe-key"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            await using var drop = admin.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE);";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static AIDeviationEvent NewDeviation(Guid runId, Guid productId, string dedupeKey) => new()
    {
        Id = Guid.NewGuid(),
        RunId = runId,
        ProductId = productId,
        MetricCode = "P2_WIDTH",
        ActualValue = 72m,
        ExpectedValue = 60m,
        Direction = "HIGH",
        Severity = AISeverity.Warning,
        Status = AIDeviationStatus.Open,
        ConfidenceScore = 0.90m,
        DetectionReason = "integration duplicate active deviation test",
        EvidenceJson = "{\"source\":\"postgres-integration-test\"}",
        DedupeKey = dedupeKey,
        ReliabilityStatus = "LiveDeviationEvidence",
        HumanReviewRequired = true,
        DecisionPolicyStatus = "advisory_only",
        DetectedAtUtc = DateTime.UtcNow,
        Source = "test"
    };

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "backend")) && Directory.Exists(Path.Combine(dir.FullName, "backend.Tests")))
                return dir.FullName;
            dir = dir.Parent;
        }

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../"));
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Bakery.Api.Tests";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

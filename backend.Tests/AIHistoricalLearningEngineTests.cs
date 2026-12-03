using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bakery.Api.Tests;

public class AIHistoricalLearningEngineTests
{
    [Fact]
    public async Task BuildsTenMinuteP1AnchoredCohort_WithStrictP1P2Matching_VisFlowAlignment_EncoderP3Window_AndPackagingBoxes()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-cohort-2000");
        var start = new DateTime(2026, 5, 17, 10, 0, 0, DateTimeKind.Utc);
        var ids = SeedProductRun(db, productsPerBox: 5, productsPerBatch: 900, visToP3DistanceMeters: 100m, lineSpeedMps: 0.5m);
        SeedP1P2(db, ids.RunId, start, count: 2000);
        SeedVis(db, ids.RunId, start.AddMinutes(20), count: 2000, shuffled: true, defects: 40);
        SeedEncoder(db, ids.RunId, start.AddMinutes(19), minutes: 10, speedMps: 0.5m);
        SeedP3(db, ids.RunId, start.AddMinutes(23).AddSeconds(20), count: 1500);
        SeedBoxWeights(db, ids.RunId, count: 300, weightG: 12400m, underweightEvery: 0);
        await db.SaveChangesAsync();

        var service = NewCohortService(db);
        await service.AnalyzeLatest10MinuteCohortAsync(new AILearningCohortRequest(ids.RunId, start, Force: true), CancellationToken.None);

        var cohort = await db.AICohortFeatureVectors.SingleAsync();
        Assert.Equal(start, cohort.P1StartUtc);
        Assert.Equal(start.AddMinutes(10), cohort.P1EndUtc);
        Assert.Equal(1, cohort.P1FirstSeq);
        Assert.Equal(2000, cohort.P1LastSeq);
        Assert.Equal(2000, cohort.P1Count);
        Assert.Equal(2000, cohort.P2Count);
        Assert.Equal(2000, cohort.P1ToP2MatchedCount);
        Assert.Equal(2000, cohort.VISCount);
        Assert.Equal(40, cohort.VISDefectCount);
        Assert.Equal(start.AddMinutes(23).AddSeconds(20), cohort.P3StartTsComputedUtc!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Equal(1500, cohort.P3Count);
        Assert.Equal(500, cohort.ManualSortLossCount);
        Assert.Equal(25m, cohort.ManualSortLossPct);
        Assert.Equal(5, cohort.ProductsPerBox);
        Assert.Equal(300, cohort.ExpectedFullBoxCount);
        Assert.Equal(0, cohort.RemainingLooseProducts);
        Assert.Equal(300, cohort.SelectedBoxCount);
        Assert.Equal(0, cohort.UnderweightBoxCount);
        Assert.Contains("P1-anchored 10-minute cohort", cohort.EvidenceJson);
        Assert.Equal(2000, await db.AIProductP1P2Matches.CountAsync());
        Assert.True(await db.AIRowPositionFeatureVectors.AnyAsync(x => x.PointCode == "P1"));
        Assert.True(await db.AIMinuteProcessFeatureVectors.AnyAsync(x => x.StageCode == "PROOFER"));
    }

    [Fact]
    public async Task PendingP3Arrival_DoesNotInventManualSortLoss()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-p3-pending");
        var start = DateTime.UtcNow.AddMinutes(-5);
        var ids = SeedProductRun(db, productsPerBox: 5, productsPerBatch: 800, visToP3DistanceMeters: 100m, lineSpeedMps: 0.5m);
        SeedP1P2(db, ids.RunId, start, count: 100);
        SeedVis(db, ids.RunId, start.AddMinutes(6), count: 100, shuffled: true, defects: 0);
        SeedEncoder(db, ids.RunId, start.AddMinutes(5), minutes: 10, speedMps: 0.5m);
        await db.SaveChangesAsync();

        await NewCohortService(db).AnalyzeLatest10MinuteCohortAsync(new AILearningCohortRequest(ids.RunId, start, Force: true), CancellationToken.None);

        var cohort = await db.AICohortFeatureVectors.SingleAsync();
        Assert.Equal(100, cohort.VISCount);
        Assert.Equal(0, cohort.P3Count);
        Assert.Equal(0, cohort.ManualSortLossCount);
        Assert.Null(cohort.ManualSortLossPct);
        Assert.Null(cohort.P3ProductsPerHour);
        Assert.Null(cohort.PackagedProductEquivalent);
        Assert.NotEqual("HIGH_MANUAL_SORT_LOSS", cohort.DominantProblemCode);
        Assert.Contains("P3ArrivalPending", cohort.EvidenceJson);
        Assert.Contains("do not interpret missing P3 as loss", cohort.EvidenceJson);
    }

    [Fact]
    public async Task PackagingKeepsLooseProductsOutOfFullBoxes()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-loose");
        var start = new DateTime(2026, 5, 17, 11, 0, 0, DateTimeKind.Utc);
        var ids = SeedProductRun(db, productsPerBox: 5, productsPerBatch: 800, visToP3DistanceMeters: 100m, lineSpeedMps: 0.5m);
        SeedP1P2(db, ids.RunId, start, count: 1503);
        SeedVis(db, ids.RunId, start.AddMinutes(20), count: 1503, shuffled: true, defects: 0);
        SeedEncoder(db, ids.RunId, start.AddMinutes(19), minutes: 10, speedMps: 0.5m);
        SeedP3(db, ids.RunId, start.AddMinutes(23).AddSeconds(20), count: 1503);
        SeedBoxWeights(db, ids.RunId, count: 300, weightG: 12400m, underweightEvery: 0);
        await db.SaveChangesAsync();

        await NewCohortService(db).AnalyzeLatest10MinuteCohortAsync(new AILearningCohortRequest(ids.RunId, start, Force: true), CancellationToken.None);

        var cohort = await db.AICohortFeatureVectors.SingleAsync();
        Assert.Equal(1503, cohort.P3Count);
        Assert.Equal(300, cohort.ExpectedFullBoxCount);
        Assert.Equal(3, cohort.RemainingLooseProducts);
        Assert.Equal(1500, cohort.PackagedProductEquivalent);
        Assert.Equal(300, cohort.SelectedBoxCount);
    }

    [Fact]
    public async Task EncoderIntegrationUsesChangingSpeedForP3Arrival()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-encoder-variable");
        var runId = Guid.NewGuid();
        var source = new DateTime(2026, 5, 17, 12, 0, 0, DateTimeKind.Utc);
        db.EncoderEvents.AddRange(
            new EncoderEvent { RunId = runId, SegmentId = 4, TsUtc = source, SpeedMps = 0.5m },
            new EncoderEvent { RunId = runId, SegmentId = 4, TsUtc = source.AddSeconds(100), SpeedMps = 1.0m },
            new EncoderEvent { RunId = runId, SegmentId = 4, TsUtc = source.AddSeconds(200), SpeedMps = 1.0m });
        await db.SaveChangesAsync();

        var arrival = await new AIEncoderTravelTimeEstimatorService(db).EstimateArrivalAsync(runId, source, 100m, fallbackSpeedMps: null, fallbackMinutes: null, CancellationToken.None);

        Assert.Equal(source.AddSeconds(150), arrival!.Value, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task DiscardedDoughBatchUsesProductsPerBatchAsVirtualLostProducts()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-dough-loss");
        var start = new DateTime(2026, 5, 17, 13, 0, 0, DateTimeKind.Utc);
        var ids = SeedProductRun(db, productsPerBox: 5, productsPerBatch: 750, visToP3DistanceMeters: 100m, lineSpeedMps: 0.5m);
        SeedP1P2(db, ids.RunId, start, count: 10);
        SeedVis(db, ids.RunId, start.AddMinutes(20), count: 10, shuffled: false, defects: 0);
        SeedEncoder(db, ids.RunId, start.AddMinutes(19), minutes: 5, speedMps: 0.5m);
        SeedP3(db, ids.RunId, start.AddMinutes(23).AddSeconds(20), count: 10);
        db.BatchWasteEvents.Add(new BatchWasteEvent
        {
            RunId = ids.RunId,
            BatchId = Guid.NewGuid(),
            TsUtc = start.AddMinutes(4),
            WasteType = OeeService.DiscardedDoughWasteTypes.First(),
            AmountKg = 100m,
            EquivalentUnits = 0m,
            ValueLoss = 0m
        });
        await db.SaveChangesAsync();

        await NewCohortService(db).AnalyzeLatest10MinuteCohortAsync(new AILearningCohortRequest(ids.RunId, start, Force: true), CancellationToken.None);

        Assert.Equal(750m, (await db.AICohortFeatureVectors.SingleAsync()).DiscardedDoughBatchVirtualProducts);
    }

    [Fact]
    public async Task NumericRecommendationIsBlockedWhenHistoricalEvidenceIsInsufficient()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-insufficient");
        var ids = SeedProductRun(db, 5, 800, 100m, 0.5m);
        var cohort = SeedStoredCohort(db, ids.ProductId, ids.RunId, DateTime.UtcNow.AddMinutes(-10), "P1_P2_ROW_LANE_IMBALANCE", underweight: 0, p3OutOfSpec: 0, manualSortPct: 1m, visDefectPct: 1m);
        await db.SaveChangesAsync();

        var result = await NewSolver(db).GenerateAsync(new AINumericRecommendationRequest(cohort.CohortId, Force: true), CancellationToken.None);

        var candidate = await db.AINumericRecommendationCandidates.SingleAsync();
        Assert.Equal("Blocked", candidate.Status);
        Assert.Contains("Not enough historical sensitivity evidence", candidate.BlockedReason);
        Assert.Contains("advisoryOnly", candidate.EvidenceJson);
    }

    [Fact]
    public async Task NumericRecommendationIsAllowedWhenComparableSensitivityEvidenceIsStrong()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-allowed");
        var ids = SeedProductRun(db, 5, 800, 100m, 0.5m);
        for (var i = 0; i < 35; i++)
        {
            var c = SeedStoredCohort(db, ids.ProductId, ids.RunId, DateTime.UtcNow.AddHours(-10).AddMinutes(i * 10), "STABLE_OR_COLLECT_MORE_DATA", underweight: 0, p3OutOfSpec: 0, manualSortPct: 1m, visDefectPct: 1m);
            c.DataQualityStatus = "Approved";
            c.P1ToP2GrowthHeight = 2m + i * 0.20m;
            db.AIProcessStageFeatureVectors.Add(new AIProcessStageFeatureVector { CohortId = c.CohortId, StageCode = "PROOFER", MetricCode = "PROOFER_TEMPERATURE_C", AvgValue = 35m + i, DataQualityStatus = "Observed" });
        }
        var current = SeedStoredCohort(db, ids.ProductId, ids.RunId, DateTime.UtcNow, "P1_P2_ROW_LANE_IMBALANCE", underweight: 0, p3OutOfSpec: 0, manualSortPct: 1m, visDefectPct: 1m);
        current.DataQualityStatus = "Approved";
        await db.SaveChangesAsync();

        await NewSolver(db).GenerateAsync(new AINumericRecommendationRequest(current.CohortId, Force: true), CancellationToken.None);

        var candidate = await db.AINumericRecommendationCandidates.OrderByDescending(x => x.Confidence).FirstAsync();
        Assert.Equal("Draft", candidate.Status);
        Assert.Null(candidate.BlockedReason);
        Assert.True(candidate.HistoricalSampleSize >= 30);
        Assert.True(candidate.Confidence >= 0.60m);
        Assert.True(candidate.HumanApprovalRequired);
        Assert.True(candidate.AdvisoryOnly);
    }

    [Fact]
    public async Task UnderweightBoxesBlockPackagingTargetReduction()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-underweight-block");
        var ids = SeedProductRun(db, 5, 800, 100m, 0.5m);
        var cohort = SeedStoredCohort(db, ids.ProductId, ids.RunId, DateTime.UtcNow, "PACKAGING_GIVEAWAY", underweight: 1, p3OutOfSpec: 0, manualSortPct: 0m, visDefectPct: 0m);
        await db.SaveChangesAsync();

        await NewSolver(db).GenerateAsync(new AINumericRecommendationRequest(cohort.CohortId, Force: true), CancellationToken.None);

        var candidate = await db.AINumericRecommendationCandidates.SingleAsync();
        Assert.Equal("Blocked", candidate.Status);
        Assert.Contains("Underweight boxes", candidate.BlockedReason);
        Assert.Equal("Unsafe", candidate.UnderweightSafetyStatus);
    }

    [Fact]
    public async Task SimulationAndVerificationPersistExpectedAndObservedOutcome()
    {
        await using var db = TestDbFactory.NewDb("ai-learning-verify");
        var ids = SeedProductRun(db, 5, 800, 100m, 0.5m);
        var baseline = SeedStoredCohort(db, ids.ProductId, ids.RunId, DateTime.UtcNow.AddMinutes(-40), "P1_P2_ROW_LANE_IMBALANCE", underweight: 0, p3OutOfSpec: 0, manualSortPct: 5m, visDefectPct: 1m);
        baseline.OeeTotal = 80m;
        db.AINumericRecommendationCandidates.Add(new AINumericRecommendationCandidate
        {
            CohortId = baseline.CohortId,
            ProductId = ids.ProductId,
            RecommendationType = "proofer temperature adjustment",
            ParameterCode = "PROOFER_TEMPERATURE_C",
            ProposedAdjustment = 1.2m,
            Unit = "C",
            HistoricalSampleSize = 40,
            Confidence = 0.74m,
            ExpectedOeeImprovement = 2m,
            ExpectedManualSortLossReduction = 1m,
            Status = "Draft",
            HumanApprovalRequired = true,
            AdvisoryOnly = true
        });
        var candidateId = db.AINumericRecommendationCandidates.Local.Single().Id;
        for (var i = 1; i <= 3; i++)
        {
            var after = SeedStoredCohort(db, ids.ProductId, ids.RunId, DateTime.UtcNow.AddMinutes(i * 10), "STABLE_OR_COLLECT_MORE_DATA", underweight: 0, p3OutOfSpec: 0, manualSortPct: 2m, visDefectPct: 1m);
            after.OeeTotal = 83m;
        }
        await db.SaveChangesAsync();

        var solver = NewSolver(db);
        await solver.SimulateAsync(candidateId, CancellationToken.None);
        await solver.VerifyAsync(new AIVerificationRequest(candidateId, HumanApproved: true, Comment: "Human-approved external trial."), CancellationToken.None);

        Assert.True(await db.AIRecommendationSimulationResults.AnyAsync(x => x.RecommendationCandidateId == candidateId));
        var verification = await db.AIRecommendationVerificationResults.SingleAsync(x => x.RecommendationCandidateId == candidateId);
        Assert.Equal("Measured", verification.VerificationStatus);
        Assert.True(verification.Success);
        Assert.Equal(3m, verification.ObservedOeeChange);
    }

    private static AICohortFeatureVectorService NewCohortService(AppDbContext db) => new(
        db,
        new AIEncoderTravelTimeEstimatorService(db),
        new ShiftResolverService(db, NullLogger<ShiftResolverService>.Instance));

    private static AINumericRecommendationSolverService NewSolver(AppDbContext db) => new(db, new AIHistoricalLearningService(db));

    private static (Guid ProductId, Guid RunId) SeedProductRun(AppDbContext db, int productsPerBox, int productsPerBatch, decimal visToP3DistanceMeters, decimal lineSpeedMps)
    {
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var product = new Product
        {
            Id = productId,
            Code = "HL",
            Name = "Historical Learning Bun",
            TargetSpeedDefaultMps = lineSpeedMps,
            VisToP3Minutes = 4,
            ValuePerUnit = 0.50m,
            NominalUnitWeightG_P3 = 80m
        };
        var limits = new ProductProcessLimits
        {
            ProductId = productId,
            VisToP3DistanceMeters = visToP3DistanceMeters,
            LineSpeedTargetMps = lineSpeedMps,
            LineSpeedMinMps = 0.1m,
            LineSpeedMaxMps = 2m,
            ProductsPerHourTarget = 12000m,
            PackProductsPerBoxTarget = productsPerBox,
            PackAverageWeightTargetG = 400m,
            PackAverageWeightMinG = 390m,
            PackAverageWeightMaxG = 430m,
            ProoferTemperatureTargetC = 37m,
            ProoferTemperatureMinC = 35m,
            ProoferTemperatureMaxC = 39m
        };
        var recipe = new ProductRecipe { ProductId = productId, ProductsPerBatch = productsPerBatch, IsCurrent = true, Version = 1 };
        var run = new Run { Id = runId, ProductId = productId, StartUtc = DateTime.UtcNow.AddHours(-2), Status = RunStatus.Running, LineId = "LINE-1" };
        db.Products.Add(product);
        db.ProductProcessLimits.Add(limits);
        db.ProductRecipes.Add(recipe);
        db.ProductTolerances.Add(new ProductTolerance { ProductId = productId, Point = PointCode.P3, LengthMinMm = 90m, LengthMaxMm = 130m, WidthMinMm = 40m, WidthMaxMm = 70m, HeightMinMm = 20m, HeightMaxMm = 50m, VolumeMinMm3 = 70000m, VolumeMaxMm3 = 500000m });
        db.Runs.Add(run);
        return (productId, runId);
    }

    private static void SeedP1P2(AppDbContext db, Guid runId, DateTime p1Start, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            var row = ((i - 1) / 5) % 4 + 1;
            var pos = ((i - 1) % 5) + 1;
            var p1Ts = p1Start.AddMilliseconds(i * 250);
            db.MeasurementEvents.Add(Measure(runId, PointCode.P1, i, p1Ts, row, pos, 100m + pos, 50m, 25m));
            db.MeasurementEvents.Add(Measure(runId, PointCode.P2, i, p1Start.AddMinutes(12).AddMilliseconds(i * 300), row, pos, 104m + pos, 52m, 28m));
        }
    }

    private static MeasurementEvent Measure(Guid runId, PointCode point, int seq, DateTime ts, int row, int pos, decimal length, decimal width, decimal height) => new()
    {
        RunId = runId,
        Point = point,
        PieceSeqIndex = seq,
        TsUtc = ts,
        RowIndex = row,
        PosInRow = pos,
        LengthMm = length,
        WidthMm = width,
        HeightMm = height,
        VolumeMm3 = length * width * height,
        EstimatedWeightG = 80m,
        DoughTemperatureC = point == PointCode.P1 ? 24m : null,
        PieceUid = $"{point}-{seq:D5}"
    };

    private static void SeedVis(AppDbContext db, Guid runId, DateTime firstTs, int count, bool shuffled, int defects)
    {
        var order = Enumerable.Range(1, count).ToList();
        if (shuffled && count >= 4)
        {
            (order[0], order[2]) = (order[2], order[0]);
            (order[1], order[3]) = (order[3], order[1]);
        }
        for (var i = 0; i < order.Count; i++)
        {
            db.VisualDefectEvents.Add(new VisualDefectEvent
            {
                RunId = runId,
                PieceSeqIndex = order[i],
                TsUtc = firstTs.AddMilliseconds(i * 5),
                IsDefect = i < defects,
                DefectType = i < defects ? "BAKE_DEFECT" : "OK"
            });
        }
    }

    private static void SeedEncoder(AppDbContext db, Guid runId, DateTime start, int minutes, decimal speedMps)
    {
        for (var i = 0; i <= minutes; i++)
        {
            db.EncoderEvents.Add(new EncoderEvent { RunId = runId, SegmentId = 4, TsUtc = start.AddMinutes(i), SpeedMps = speedMps, IsStopped = false });
        }
    }

    private static void SeedP3(AppDbContext db, Guid runId, DateTime start, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            db.MeasurementEvents.Add(Measure(runId, PointCode.P3, i, start.AddMilliseconds((i - 1) * 5), row: 1, pos: 1, length: 110m, width: 55m, height: 30m));
        }
    }

    private static void SeedBoxWeights(AppDbContext db, Guid runId, int count, decimal weightG, int underweightEvery)
    {
        var start = DateTime.UtcNow.AddMinutes(-30);
        for (var i = 1; i <= count; i++)
        {
            db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = start.AddSeconds(i), WeightG = underweightEvery > 0 && i % underweightEvery == 0 ? 380m : weightG });
        }
    }

    private static AICohortFeatureVector SeedStoredCohort(AppDbContext db, Guid productId, Guid runId, DateTime start, string dominant, int underweight, int p3OutOfSpec, decimal manualSortPct, decimal visDefectPct)
    {
        var c = new AICohortFeatureVector
        {
            CohortId = Guid.NewGuid(),
            RunId = runId,
            ProductId = productId,
            LineId = "LINE-1",
            P1StartUtc = start,
            P1EndUtc = start.AddMinutes(10),
            P1Count = 1000,
            P2Count = 1000,
            P1ToP2MatchedCount = 1000,
            VISCount = 1000,
            VISDefectCount = (int)Math.Round(visDefectPct * 10m),
            VISDefectRatePct = visDefectPct,
            P3Count = 950,
            ManualSortLossCount = (int)Math.Round(manualSortPct * 10m),
            ManualSortLossPct = manualSortPct,
            ProductsPerBox = 5,
            ExpectedFullBoxCount = 190,
            RemainingLooseProducts = 0,
            UnderweightBoxCount = underweight,
            UnderweightFullBoxLossUnits = underweight * 5,
            GiveawayKg = dominant == "PACKAGING_GIVEAWAY" ? 2.5m : 0m,
            ProducedProductsPerHour = 6000m,
            P3ProductsPerHour = 5700m,
            OeeTotal = 82m,
            P3OutOfSpecCount = p3OutOfSpec,
            P3OutOfSpecPct = p3OutOfSpec,
            DominantProblemCode = dominant,
            DominantProblemSummary = dominant,
            LineModelConfidence = 95m,
            DataCompletenessScore = 95m,
            DataQualityStatus = "Approved",
            DecisionPolicyStatus = "AdvisoryOnlyHumanApprovalRequired",
            RecommendationAllowed = true,
            Source = "test"
        };
        db.AICohortFeatureVectors.Add(c);
        return c;
    }
}

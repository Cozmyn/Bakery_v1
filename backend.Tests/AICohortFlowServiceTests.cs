using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Bakery.Api.Tests;

public class AICohortFlowServiceTests
{
    [Fact]
    public async Task Latest20_CreatesPhysicalCohort_MapsP2Strict_AndVisP3ByTime()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-strict");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        await db.SaveChangesAsync();

        var service = NewCohortService(db);
        var result = await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(4, cohort.P1Count);
        Assert.Equal(4, cohort.P2Count);
        Assert.Equal(4, cohort.VisTotalCount);
        Assert.Equal(1, cohort.VisDefectCount);
        Assert.Equal(4, cohort.P3Count);
        Assert.Equal(AICohortMatchingMode.Inferred, cohort.MatchingMode);
        Assert.Equal(2, cohort.PackagingMatchedBoxCount);
        Assert.Contains("P1 to P2 is strict one-to-one", cohort.TrustExplanation);
        Assert.Contains("VIS is evaluated by the delayed 10-minute time/count cohort", cohort.TrustExplanation);
        Assert.Contains("P3 is inferred by time/count after manual sorting", cohort.TrustExplanation);
        Assert.Contains("manual sorting", cohort.EvidenceJson);
        Assert.NotNull(result);
    }

    [Fact]
    public async Task PackagingLoss_ModelsUnderweightAsFullBoxLoss_AndGiveawayAgainstTarget()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-packaging-loss");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: true);
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(1, cohort.UnderweightBoxCount);
        Assert.Equal(0.500m, cohort.UnderweightFullBoxLossKg);
        Assert.Null(cohort.PackagingRejectValue);
        Assert.True(cohort.GiveawayKg > 0m);
        Assert.Contains("underweightFullBoxLossKg", cohort.PackagingMatchJson);
    }

    [Fact]
    public async Task TrustRate_IsLower_WhenPackagingIsMissingOrPartial()
    {
        await using var completeDb = TestDbFactory.NewDb("ai-cohort-trust-packaging-complete");
        var (completeRun, completeNow) = SeedCohort(completeDb, strictP3: true, underweightBox: false);
        await completeDb.SaveChangesAsync();
        await NewCohortService(completeDb).CreateOrUpdateLatest20Async(new AICohortReviewRequest(completeRun, completeNow, true), CancellationToken.None);
        var completeTrust = completeDb.AICohortFlowWindows.Single().TrustRate;

        await using var partialDb = TestDbFactory.NewDb("ai-cohort-trust-packaging-missing");
        var (partialRun, partialNow) = SeedCohort(partialDb, strictP3: true, underweightBox: false, addPackaging: false);
        await partialDb.SaveChangesAsync();
        await NewCohortService(partialDb).CreateOrUpdateLatest20Async(new AICohortReviewRequest(partialRun, partialNow, true), CancellationToken.None);
        var partial = partialDb.AICohortFlowWindows.Single();

        Assert.True(completeTrust > partial.TrustRate);
        Assert.Equal(AICohortMatchingMode.Partial, partial.MatchingMode);
        Assert.True(partial.IsPartial);
    }

    [Fact]
    public async Task Latest20_DoesNotUsePieceSeqZero_AsStrictCohortLink()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-seq-zero-guard");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        foreach (var measurement in db.MeasurementEvents)
        {
            measurement.PieceSeqIndex = 0;
            measurement.PieceUid = $"{measurement.Point}-zero-{measurement.TsUtc.Ticks}";
        }
        foreach (var defect in db.VisualDefectEvents) defect.PieceSeqIndex = 0;
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Null(cohort.PieceSeqStart);
        Assert.Null(cohort.PieceSeqEnd);
        Assert.Equal(0, cohort.P2Count);
        Assert.Equal(AICohortMatchingMode.Inferred, cohort.MatchingMode);
        Assert.True(cohort.IsPartial);
        Assert.DoesNotContain("strictly mapped by PieceSeqIndex", cohort.TrustExplanation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Latest20_UsesFirstP1Timestamp_ForEarlySignalTrustTier()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-early-signal");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now.AddMinutes(-5), true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Contains("early signal", cohort.TrustExplanation, StringComparison.OrdinalIgnoreCase);
        Assert.True(cohort.TrustRate <= 45m);
    }

    [Fact]
    public async Task Latest20_DoesNotInflateThroughput_WhenP3IsInferredAndCapturesMorePieces()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-inferred-p3-throughput");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false);
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        for (var i = 5; i <= 12; i++)
            db.MeasurementEvents.Add(Measurement(runId, PointCode.P3, start.AddMinutes(10 + i), i + 100, row: null, pos: null, weight: 126m));
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.True(cohort.P3Count > cohort.P1Count);
        Assert.True(cohort.IsPartial);
        Assert.True(cohort.TrustRate <= 40m);
        Assert.Equal(24m, cohort.ProductsPerHour);
        Assert.Null(cohort.InferredP3OutputPerHour);
        Assert.Null(cohort.InferredPackagedSellableProductsPerHour);
        Assert.True(cohort.SellableProductsPerHour <= cohort.ProductsPerHour);
        Assert.Contains("P3_WINDOW_CONTAMINATED_OR_OVERLAPPING", cohort.EvidenceJson);
        Assert.Contains("P3_WINDOW_CONTAMINATION", cohort.AlertJson);
    }

    [Fact]
    public async Task Latest20_TreatsLowerP3Count_AsPlausibleManualSortLoss_WhenWithinConfiguredRange()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-p3-manual-sort-loss-plausible");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false, pieceCount: 10);
        var p3RowsToRemove = db.MeasurementEvents
            .Where(x => x.RunId == runId && x.Point == PointCode.P3)
            .OrderByDescending(x => x.PieceSeqIndex)
            .Take(2)
            .ToList();
        db.MeasurementEvents.RemoveRange(p3RowsToRemove);
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(10, cohort.P1Count);
        Assert.Equal(8, cohort.P3Count);
        Assert.Contains("P3_PLAUSIBLE_INFERRED_WINDOW", cohort.EvidenceJson);
        Assert.DoesNotContain("P3_WINDOW_CONTAMINATED_OR_OVERLAPPING", cohort.EvidenceJson);
        Assert.Contains("manualSortLossEstimate", cohort.EvidenceJson);
    }

    [Fact]
    public async Task Latest20_SplitsOutputKpis_WhenManualSortingRemovesProducts()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-output-kpi-split");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false, pieceCount: 10);
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        var p3RowsToRemove = db.MeasurementEvents
            .Where(x => x.RunId == runId && x.Point == PointCode.P3)
            .OrderByDescending(x => x.PieceSeqIndex)
            .Take(3)
            .ToList();
        db.MeasurementEvents.RemoveRange(p3RowsToRemove);
        db.PackagingLoadEvents.RemoveRange(db.PackagingLoadEvents.Where(x => x.RunId == runId));
        db.PackagingWeightEvents.RemoveRange(db.PackagingWeightEvents.Where(x => x.RunId == runId));
        for (var b = 0; b < 4; b++)
        {
            var ts = start.AddMinutes(33 + b);
            db.PackagingLoadEvents.Add(new PackagingLoadEvent { RunId = runId, TsUtc = ts, ProductsInBox = b == 3 ? 1 : 2, TargetProductsInBox = 2 });
            db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = ts.AddSeconds(10), WeightG = 512m });
        }
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(60m, cohort.ProducedProductsPerHour);
        Assert.Equal(60m, cohort.P2ConfirmedProductsPerHour);
        Assert.Equal(60m, cohort.VisInspectedProductsPerHour);
        Assert.Equal(54m, cohort.PreManualSortSellableProductsPerHour);
        Assert.Equal(3, cohort.ManualSortLossEstimate);
        Assert.True(cohort.InferredP3OutputPerHour.HasValue);
        Assert.Equal(36m, cohort.InferredPackagedSellableProductsPerHour);
        Assert.Contains("finalSellableOutputIsInferred", cohort.EvidenceJson);
        Assert.Contains("Pre-manual-sort sellable", cohort.EvidenceJson);
    }

    [Fact]
    public async Task Latest10_PreservesPackagingAuditHistory_OnRefresh()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-packaging-match-dedup");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        await db.SaveChangesAsync();

        var service = NewCohortService(db);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);

        var cohort = db.AICohortFlowWindows.Single();
        Assert.Equal(3, db.AICohortPackagingMatches.Count(x => x.CohortFlowWindowId == cohort.Id));
        Assert.Single(db.AICohortPackagingMatches.Where(x => x.CohortFlowWindowId == cohort.Id && x.IsCurrent));
    }

    [Fact]
    public async Task FineTune_DoesNotLowerWeightTarget_WhenUnderweightRiskIsTooHigh()
    {
        await using var db = TestDbFactory.NewDb("ai-fine-tune-underweight-block");
        var (runId, _, now) = SeedFineTuneReadyCohort(db, underweightRiskPct: 1.2m);
        await db.SaveChangesAsync();

        var adviceService = new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()));
        await adviceService.CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var advice = db.AIFineTuneRecommendations.Single();

        Assert.False(advice.AdviceAvailable);
        Assert.Equal("underweight_risk_too_high", advice.NoAdviceReason);
        Assert.True(advice.AdvisoryOnly);
    }

    [Fact]
    public async Task FineTune_IncludesExpectedOutput_AndApprovalFlags_WhenAdviceAvailable()
    {
        await using var db = TestDbFactory.NewDb("ai-fine-tune-expected-output");
        var (runId, _, now) = SeedFineTuneReadyCohort(db);
        await db.SaveChangesAsync();

        var adviceService = new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()));
        await adviceService.CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var advice = db.AIFineTuneRecommendations.Single();

        Assert.True(advice.AdviceAvailable);
        Assert.True(advice.ApprovalRequired);
        Assert.True(advice.AdvisoryOnly);
        Assert.Contains("averageBoxWeightG", advice.ExpectedAfterAdjustmentJson);
        Assert.Contains("advisoryOnly", advice.SuggestionJson);
    }

    [Fact]
    public async Task RowBalance_DetectsLeftSideSmaller()
    {
        await using var db = TestDbFactory.NewDb("ai-row-balance");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, leftSideSmall: true);
        await db.SaveChangesAsync();
        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var rowJson = db.AICohortFlowWindows.Single().RowBalanceJson;

        using var doc = JsonDocument.Parse(rowJson);
        Assert.Equal("left_side_smaller", doc.RootElement.GetProperty("dominantPattern").GetString());
    }


    [Fact]
    public async Task Latest20_UsesStableMinuteBucket_AndUpdatesSameWindow()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-stable-bucket");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        await db.SaveChangesAsync();

        var service = NewCohortService(db);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now.AddSeconds(10), true), CancellationToken.None);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now.AddSeconds(45), true), CancellationToken.None);

        var cohort = db.AICohortFlowWindows.Single();
        Assert.Equal(now, cohort.BucketEndUtc);
        Assert.Equal(now.AddMinutes(-10), cohort.BucketStartUtc);
        Assert.Equal(2, db.AICohortPackagingMatches.Count(x => x.CohortFlowWindowId == cohort.Id));
        Assert.Single(db.AICohortPackagingMatches.Where(x => x.CohortFlowWindowId == cohort.Id && x.IsCurrent));
    }

    [Fact]
    public async Task Latest20_DoesNotUsePieceUidOrPieceLink_ForP3AfterManualSorting()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-p3-pieceuid-link");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false);
        for (var i = 1; i <= 4; i++)
        {
            db.PieceLinks.Add(new PieceLink
            {
                RunId = runId,
                FromPoint = nameof(PointCode.P1),
                ToPoint = nameof(PointCode.P3),
                FromPieceUid = $"P1-{i}",
                ToPieceUid = $"P3-{i + 100}",
                Confidence = 0.90m
            });
        }
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(4, cohort.P3Count);
        Assert.Equal(AICohortMatchingMode.Inferred, cohort.MatchingMode);
        Assert.DoesNotContain("PieceUid/PieceLink", cohort.EvidenceJson);
        Assert.Contains("manual sorting", cohort.EvidenceJson);
    }

    [Fact]
    public async Task Latest20_PopulatesShiftCode_WhenShiftCalendarExists()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-shift-code");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        db.ShiftCalendars.Add(new ShiftCalendar { ShiftCode = "A", ShiftName = "Morning", StartHour = 6, StartMinute = 0, DurationMinutes = 480, SortOrder = 10 });
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);

        Assert.Equal("A", db.AICohortFlowWindows.Single().ShiftCode);
    }

    [Fact]
    public async Task RowBalance_DoesNotFail_WhenPositionZeroIsUsed()
    {
        await using var db = TestDbFactory.NewDb("ai-row-balance-zero-position");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        foreach (var measurement in db.MeasurementEvents.Where(x => x.Point == PointCode.P1 || x.Point == PointCode.P2))
        {
            measurement.RowIndex = 0;
            measurement.PosInRow = 0;
        }
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        using var doc = JsonDocument.Parse(db.AICohortFlowWindows.Single().RowBalanceJson);

        Assert.True(doc.RootElement.GetProperty("positions").GetInt32() >= 1);
    }

    [Fact]
    public async Task FineTune_UsesCooldown_ForRepeatedSimilarAdvice()
    {
        await using var db = TestDbFactory.NewDb("ai-fine-tune-cooldown");
        var (runId, productId, now) = SeedFineTuneReadyCohort(db);
        var secondCohortId = AddFineTuneReadyCohort(db, runId, productId, now.AddMinutes(-20), now.AddMinutes(-1), underweightRiskPct: 0m);
        await db.SaveChangesAsync();

        var adviceService = new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()));
        await adviceService.CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        await adviceService.CreateAdviceAsync(new AIFineTuneReviewRequest(runId, secondCohortId, now), CancellationToken.None);

        var latest = db.AIFineTuneRecommendations.OrderByDescending(x => x.RecommendationCreatedAtUtc).First();
        Assert.False(latest.AdviceAvailable);
        Assert.Equal("cooldown_active", latest.NoAdviceReason);
    }


    [Fact]
    public async Task Latest20_WritesExplainableTrustComponents_BenchmarkAndPredictionJson()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-step3-json");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        var productId = db.Runs.Single(x => x.Id == runId).ProductId;
        for (var i = 1; i <= 24; i++)
        {
            db.AICohortFlowWindows.Add(new AICohortFlowWindow
            {
                RunId = runId,
                ProductId = productId,
                BucketStartUtc = now.AddMinutes(-10 - i * 20),
                BucketEndUtc = now.AddMinutes(-i * 20),
                WindowMinutes = 10,
                P1Count = 100,
                P2Count = 100,
                VisTotalCount = 100,
                P3Count = 100,
                PackagingMatchedBoxCount = 25,
                ProductsPerHour = 300m + i,
                SellableProductsPerHour = 295m + i,
                AverageBoxWeightG = 500m + (i % 3),
                AverageP1EstimatedWeightG = 123m + (i % 2),
                AverageP2EstimatedWeightG = 124m + (i % 2),
                AverageP3EstimatedWeightG = 125m + (i % 2),
                TrustRate = 80m,
                IsMatured = true,
                IsPartial = false
            });
        }
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.OrderByDescending(x => x.BucketEndUtc).First();

        Assert.Contains("Trust", cohort.TrustExplanation);
        Assert.Contains("P1/P2 are strictly aligned", cohort.TrustExplanation);
        Assert.Contains("components", cohort.EvidenceJson);
        Assert.Contains("deltaFromP1", cohort.EvidenceJson);
        Assert.Contains("rollingBaseline", cohort.BenchmarkComparisonJson);
        Assert.Contains("capability", cohort.BenchmarkComparisonJson);
        Assert.Contains("signalStability", cohort.BenchmarkComparisonJson);
        Assert.Contains("lowTrustPrediction", cohort.PredictionJson);
    }


    [Fact]
    public async Task RefreshPartialCohorts_ReevaluatesOriginalWindow_WhenPackagingArrivesLater()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-step4-refresh-mature");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, addPackaging: false);
        await db.SaveChangesAsync();

        var service = NewCohortService(db);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var initial = db.AICohortFlowWindows.Single();
        Assert.True(initial.IsPartial);
        Assert.False(initial.IsMatured);
        Assert.Equal(0, initial.PackagingMatchedBoxCount);

        var runStart = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        db.PackagingLoadEvents.Add(new PackagingLoadEvent { RunId = runId, TsUtc = runStart.AddMinutes(18), ProductsInBox = 2, TargetProductsInBox = 2 });
        db.PackagingLoadEvents.Add(new PackagingLoadEvent { RunId = runId, TsUtc = runStart.AddMinutes(19), ProductsInBox = 2, TargetProductsInBox = 2 });
        db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = runStart.AddMinutes(18), WeightG = 510m });
        db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = runStart.AddMinutes(19), WeightG = 512m });
        await db.SaveChangesAsync();

        await service.RefreshPartialCohortsAsync(new AICohortMatureRefreshRequest(runId, now.AddMinutes(60), 5), CancellationToken.None);
        var refreshed = db.AICohortFlowWindows.Single();

        Assert.Equal(initial.Id, refreshed.Id);
        Assert.Equal(initial.BucketStartUtc, refreshed.BucketStartUtc);
        Assert.Equal(2, refreshed.PackagingMatchedBoxCount);
        Assert.True(refreshed.IsMatured);
        Assert.False(refreshed.IsPartial);
    }

    [Fact]
    public async Task Summary_ExposesMaturityAndRiskFields_ForControllerDashboard()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-step4-summary");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        db.AICohortFlowWindows.Add(new AICohortFlowWindow { RunId = runId, ProductId = productId, BucketStartUtc = DateTime.UtcNow.AddMinutes(-80), BucketEndUtc = DateTime.UtcNow.AddMinutes(-60), IsMatured = true, IsPartial = false, TrustRate = 78m, AlertJson = "[]" });
        db.AICohortFlowWindows.Add(new AICohortFlowWindow { RunId = runId, ProductId = productId, BucketStartUtc = DateTime.UtcNow.AddMinutes(-20), BucketEndUtc = DateTime.UtcNow, IsMatured = false, IsPartial = true, TrustRate = 32m, AlertJson = "[{\"code\":\"unstable_signal\"}]" });
        await db.SaveChangesAsync();

        var summary = await NewCohortService(db).GetSummaryAsync(CancellationToken.None);
        var json = JsonSerializer.Serialize(summary);

        Assert.Contains("latestMature", json);
        Assert.Contains("latestPartial", json);
        Assert.Contains("lowTrust", json);
        Assert.Contains("unstableSignal", json);
        Assert.Contains("refresh-mature", json);
        Assert.Contains("cannot modify machines", json);
    }

    [Fact]
    public async Task FineTuneReview_PrefersMatureCohort_OverLatestPartialCohort()
    {
        await using var db = TestDbFactory.NewDb("ai-fine-tune-step4-mature-selection");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var matureId = Guid.NewGuid();
        var partialId = Guid.NewGuid();
        var now = new DateTime(2026, 5, 16, 10, 0, 0, DateTimeKind.Utc);
        db.AICohortFlowWindows.Add(new AICohortFlowWindow { Id = matureId, RunId = runId, ProductId = productId, BucketStartUtc = now.AddMinutes(-80), BucketEndUtc = now.AddMinutes(-60), IsMatured = true, IsPartial = false, TrustRate = 70m, P1Count = 100 });
        db.AICohortFlowWindows.Add(new AICohortFlowWindow { Id = partialId, RunId = runId, ProductId = productId, BucketStartUtc = now.AddMinutes(-20), BucketEndUtc = now, IsMatured = false, IsPartial = true, TrustRate = 45m, P1Count = 100 });
        await db.SaveChangesAsync();

        var adviceService = new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()));
        var review = await adviceService.ReviewAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var json = JsonSerializer.Serialize(review);

        Assert.Contains(matureId.ToString(), json);
        Assert.DoesNotContain(partialId.ToString(), json);
        Assert.Contains("mature", json);
    }

    [Fact]
    public async Task Benchmark_ExcludesPartialAndLowTrustCohorts_FromHistoricalBaseline()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-step2-benchmark-filter");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        var productId = db.Runs.Single(x => x.Id == runId).ProductId;
        for (var i = 1; i <= 6; i++)
        {
            db.AICohortFlowWindows.Add(new AICohortFlowWindow
            {
                RunId = runId,
                ProductId = productId,
                BucketStartUtc = now.AddMinutes(-10 - i * 20),
                BucketEndUtc = now.AddMinutes(-i * 20),
                WindowMinutes = 10,
                P1Count = 120,
                P2Count = 120,
                VisTotalCount = 120,
                P3Count = 120,
                PackagingMatchedBoxCount = 30,
                AverageBoxWeightG = 505m + i,
                SellableProductsPerHour = 360m + i,
                TrustRate = i <= 3 ? 80m : 30m,
                IsMatured = i <= 3,
                IsPartial = i > 3
            });
        }
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        using var doc = JsonDocument.Parse(db.AICohortFlowWindows.OrderByDescending(x => x.BucketEndUtc).First().BenchmarkComparisonJson);

        Assert.Equal(3, doc.RootElement.GetProperty("historicalSampleCount").GetInt32());
        Assert.True(doc.RootElement.GetProperty("filteredOutCount").GetInt32() >= 3);
        Assert.Contains("baseline_filtered", doc.RootElement.GetProperty("warnings").ToString());
    }

    [Fact]
    public async Task Benchmark_DoesNotComputeCapability_FromCohortAveragesOnly()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-step2-no-false-capability");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        var productId = db.Runs.Single(x => x.Id == runId).ProductId;
        for (var i = 1; i <= 30; i++)
        {
            db.AICohortFlowWindows.Add(new AICohortFlowWindow
            {
                RunId = runId,
                ProductId = productId,
                BucketStartUtc = now.AddMinutes(-10 - i * 20),
                BucketEndUtc = now.AddMinutes(-i * 20),
                WindowMinutes = 10,
                P1Count = 120,
                P2Count = 120,
                VisTotalCount = 120,
                P3Count = 120,
                PackagingMatchedBoxCount = 30,
                AverageBoxWeightG = 500m + (i % 5),
                TrustRate = 82m,
                IsMatured = true,
                IsPartial = false
            });
        }
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        using var doc = JsonDocument.Parse(db.AICohortFlowWindows.OrderByDescending(x => x.BucketEndUtc).First().BenchmarkComparisonJson);

        var boxCapability = doc.RootElement.GetProperty("capability").GetProperty("boxWeightG");
        Assert.False(boxCapability.GetProperty("available").GetBoolean());
        Assert.Contains("raw observations", boxCapability.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Latest20_FlagsSequenceGaps_AsDataQualityRisk()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-step2-sequence-gap");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false);
        var lateP1 = db.MeasurementEvents.First(x => x.RunId == runId && x.Point == PointCode.P1 && x.PieceSeqIndex == 4);
        lateP1.PieceSeqIndex = 40;
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.True(cohort.IsPartial);
        Assert.Contains("PieceSeqIndex gap", cohort.EvidenceJson);
        Assert.Contains("Data quality warnings", cohort.TrustExplanation);
        Assert.Contains("DATA_QUALITY_WARNING", cohort.AlertJson);
    }


    [Fact]
    public async Task FineTuneReview_DoesNotRefreshCohortImplicitly_WhenPackagingArrivesLater()
    {
        await using var db = TestDbFactory.NewDb("ai-step3-no-hidden-refresh");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, addPackaging: false, pieceCount: 6);
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohortBefore = db.AICohortFlowWindows.Single();
        Assert.True(cohortBefore.IsPartial);
        Assert.Equal(0, cohortBefore.PackagingMatchedBoxCount);

        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        for (var b = 0; b < 3; b++)
        {
            var ts = start.AddMinutes(18 + b);
            db.PackagingLoadEvents.Add(new PackagingLoadEvent { RunId = runId, TsUtc = ts, ProductsInBox = 2, TargetProductsInBox = 2 });
            db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = ts, WeightG = 512m });
        }
        await db.SaveChangesAsync();

        var adviceService = new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()));
        var review = await adviceService.ReviewAsync(new AIFineTuneReviewRequest(runId, null, now.AddMinutes(30)), CancellationToken.None);
        var cohortAfter = db.AICohortFlowWindows.Single();
        var json = JsonSerializer.Serialize(review);

        Assert.True(cohortAfter.IsPartial);
        Assert.Equal(0, cohortAfter.PackagingMatchedBoxCount);
        Assert.Contains("refreshPerformed", json);
        Assert.Contains("false", json);
        Assert.Contains("refreshRecommended", json);
    }

    [Fact]
    public async Task FineTuneAdvice_SuppressesDuplicateRecommendations_ForSameCohort()
    {
        await using var db = TestDbFactory.NewDb("ai-step3-duplicate-advice-guard");
        var (runId, _, now) = SeedFineTuneReadyCohort(db);
        await db.SaveChangesAsync();

        var adviceService = new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()));
        var first = await adviceService.CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var second = await adviceService.CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var secondJson = JsonSerializer.Serialize(second);

        Assert.Single(db.AIFineTuneRecommendations);
        Assert.Contains("advice_already_exists_for_current_cohort", secondJson);
        Assert.Contains("duplicateSuppressed", secondJson);
    }

    [Fact]
    public async Task FineTuneReview_FindsOlderMatureCohort_EvenAfterMoreThan250PartialCohorts()
    {
        await using var db = TestDbFactory.NewDb("ai-step3-resolve-mature-filter-db");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, pieceCount: 6);
        var productId = db.Runs.Single(x => x.Id == runId).ProductId;
        var matureId = Guid.NewGuid();
        db.AICohortFlowWindows.Add(new AICohortFlowWindow
        {
            Id = matureId,
            RunId = runId,
            ProductId = productId,
            BucketStartUtc = now.AddHours(-12).AddMinutes(-20),
            BucketEndUtc = now.AddHours(-12),
            WindowMinutes = 10,
            P1Count = 100,
            P2Count = 100,
            VisTotalCount = 100,
            P3Count = 100,
            PackagingMatchedBoxCount = 25,
            TrustRate = 82m,
            IsMatured = true,
            IsPartial = false,
            MatchingMode = AICohortMatchingMode.Inferred,
            TrustExplanation = "Mature trusted cohort"
        });
        for (var i = 0; i < 300; i++)
        {
            db.AICohortFlowWindows.Add(new AICohortFlowWindow
            {
                RunId = runId,
                ProductId = productId,
                BucketStartUtc = now.AddMinutes(-20 - i),
                BucketEndUtc = now.AddMinutes(-i),
                WindowMinutes = 10,
                P1Count = 5,
                P2Count = 0,
                VisTotalCount = 0,
                P3Count = 0,
                PackagingMatchedBoxCount = 0,
                TrustRate = 20m,
                IsMatured = false,
                IsPartial = true,
                MatchingMode = AICohortMatchingMode.NotAvailable,
                TrustExplanation = "Partial latest cohort"
            });
        }
        await db.SaveChangesAsync();

        var adviceService = new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()));
        var review = await adviceService.ReviewAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var json = JsonSerializer.Serialize(review);
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("review_ready", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal(matureId, doc.RootElement.GetProperty("selectedCohortFlowWindowId").GetGuid());
        Assert.Equal(matureId, doc.RootElement.GetProperty("cohort").GetProperty("Id").GetGuid());
        Assert.Equal("mature", doc.RootElement.GetProperty("maturity").GetString());
    }

    [Fact]
    public async Task Latest20_UsesExactP1PieceSeqSet_ForP2Only_AndTimeWindowForP3()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-exact-p1-seq-set");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, pieceCount: 3);
        var seqMap = new Dictionary<int, int> { [1] = 10, [2] = 11, [3] = 15 };
        foreach (var measurement in db.MeasurementEvents.Where(x => x.RunId == runId && (x.Point == PointCode.P1 || x.Point == PointCode.P2 || x.Point == PointCode.P3)))
        {
            if (seqMap.TryGetValue(measurement.PieceSeqIndex, out var mapped))
            {
                measurement.PieceSeqIndex = mapped;
                measurement.PieceUid = $"{measurement.Point}-{mapped}";
            }
        }
        foreach (var defect in db.VisualDefectEvents.Where(x => x.RunId == runId))
        {
            if (seqMap.TryGetValue(defect.PieceSeqIndex, out var mapped)) defect.PieceSeqIndex = mapped;
        }
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        db.MeasurementEvents.Add(Measurement(runId, PointCode.P3, start.AddMinutes(12), 12, row: null, pos: null, weight: 126m));
        db.MeasurementEvents.Add(Measurement(runId, PointCode.P3, start.AddMinutes(13), 13, row: null, pos: null, weight: 126m));
        db.MeasurementEvents.Add(Measurement(runId, PointCode.P3, start.AddMinutes(14), 14, row: null, pos: null, weight: 126m));
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(3, cohort.P1Count);
        Assert.Equal(3, cohort.P2Count);
        Assert.Equal(6, cohort.P3Count);
        Assert.True(cohort.IsPartial);
        Assert.Contains("strict exact P1 PieceSeqIndex set", cohort.EvidenceJson);
        Assert.Contains("time-window inference after manual sorting", cohort.EvidenceJson);
        Assert.Contains("PieceSeqIndex gap", cohort.TrustExplanation);
    }

    [Fact]
    public async Task Latest20_UsesVisTimeCountCohort_WhenOrderIsShuffledAndEventsAreCloseTogether()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-vis-sequence-membership");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, pieceCount: 4);
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);

        // VIS order is random and extra VIS rows in the same fast-flow 10-minute cohort are counted by time/count.
        // VIS PieceSeqIndex is used only to aggregate duplicate defect rows, not to exclude cohort products.
        var existing = db.VisualDefectEvents.Where(x => x.RunId == runId).ToList();
        existing[0].TsUtc = start.AddMinutes(11);
        existing[1].TsUtc = start.AddMinutes(8);
        existing[2].TsUtc = start.AddMinutes(10);
        existing[3].TsUtc = start.AddMinutes(9);
        db.VisualDefectEvents.Add(new VisualDefectEvent { RunId = runId, TsUtc = start.AddMinutes(9.5), PieceSeqIndex = 130, IsDefect = true, DefectType = "ADJACENT" });
        db.VisualDefectEvents.Add(new VisualDefectEvent { RunId = runId, TsUtc = start.AddMinutes(9.6), PieceSeqIndex = 131, IsDefect = true, DefectType = "ADJACENT" });
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(6, cohort.VisTotalCount);
        Assert.Equal(3, cohort.VisDefectCount);
        Assert.Contains("time_count_cohort_fast_flow", cohort.EvidenceJson);
        Assert.Contains("ADJACENT", cohort.EvidenceJson);
    }

    [Fact]
    public async Task Latest20_UsesVisTimeCountCohort_WhenVisSequenceNumbersAreMissing()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-vis-time-fallback");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, pieceCount: 4);
        foreach (var defect in db.VisualDefectEvents.Where(x => x.RunId == runId)) defect.PieceSeqIndex = 0;
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(4, cohort.VisTotalCount);
        Assert.Contains("time_count_cohort_fast_flow", cohort.EvidenceJson);
        Assert.Contains("VIS/VIES is evaluated as a delayed 10-minute time/count cohort", cohort.EvidenceJson);
    }

    [Fact]
    public async Task Latest20_AggregatesMultipleVisDefectRows_PerPhysicalProduct()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-vis-product-defects");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, pieceCount: 4);
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        db.VisualDefectEvents.Add(new VisualDefectEvent { RunId = runId, TsUtc = start.AddMinutes(9), PieceSeqIndex = 2, IsDefect = true, DefectType = "COLOR" });
        db.VisualDefectEvents.Add(new VisualDefectEvent { RunId = runId, TsUtc = start.AddMinutes(9.1), PieceSeqIndex = 2, IsDefect = true, DefectType = "CRACK" });
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(4, cohort.VisTotalCount);
        Assert.Equal(1, cohort.VisDefectCount);
        Assert.Contains("defectEventRows", cohort.EvidenceJson);
        Assert.Contains("aggregated by distinct PieceSeqIndex", cohort.EvidenceJson);
    }

    [Fact]
    public async Task Latest20_CollapsesDuplicateSequenceRows_AndPenalizesDataQuality()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-duplicate-seq-collapse");
        var (runId, now) = SeedCohort(db, strictP3: true, underweightBox: false, pieceCount: 4);
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        db.MeasurementEvents.Add(Measurement(runId, PointCode.P1, start.AddMinutes(2.5), 2, row: 1, pos: 2, weight: 130m));
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(4, cohort.P1Count);
        Assert.Equal(4, cohort.P3Count);
        Assert.True(cohort.IsPartial);
        Assert.Contains("Duplicate P1 PieceSeqIndex", cohort.EvidenceJson);
        Assert.DoesNotContain("Duplicate P3 PieceSeqIndex", cohort.EvidenceJson);
    }

    [Fact]
    public async Task FineTuneAdvice_BlocksWhenCohortIsNotMatureOrPartial()
    {
        await using var db = TestDbFactory.NewDb("ai-finetune-hard-gate-mature-partial");
        var (runId, _, now) = SeedFineTuneReadyCohort(db, matured: false, partial: true, trustRate: 78m);
        await db.SaveChangesAsync();

        var advice = await new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config())).CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var json = JsonSerializer.Serialize(advice);

        Assert.Contains("no_advice", json);
        Assert.Contains("cohort_not_mature", json);
    }

    [Fact]
    public async Task FineTuneAdvice_BlocksWhenPredictedUnderweightRiskWouldExceedSafeThreshold()
    {
        await using var db = TestDbFactory.NewDb("ai-finetune-predicted-underweight-risk");
        var (runId, _, now) = SeedFineTuneReadyCohort(db, underweightRiskPct: 0m);
        await db.SaveChangesAsync();

        var strictConfig = Config(new Dictionary<string, string?> { ["Advisor:FineTune:MaxUnderweightRiskPctAllowed"] = "0.1" });
        var advice = await new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(strictConfig)).CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var json = JsonSerializer.Serialize(advice);

        Assert.Contains("no_advice", json);
        Assert.Contains("predicted_underweight_risk_too_high", json);
    }

    [Fact]
    public async Task FineTuneAdvice_RequiresStableBenchmarkAndHighPackagingQuality()
    {
        await using var db = TestDbFactory.NewDb("ai-finetune-stability-packaging-gates");
        var (runId, _, now) = SeedFineTuneReadyCohort(db, stableSignal: false, packagingQualityScore: 98m);
        var badPackagingRun = Guid.NewGuid();
        var productId = db.Runs.Single(x => x.Id == runId).ProductId;
        db.Runs.Add(new Run { Id = badPackagingRun, ProductId = productId, StartUtc = now.AddHours(-2), Status = RunStatus.Running, LineId = "LINE-1" });
        AddFineTuneReadyCohort(db, badPackagingRun, productId, now.AddHours(-2), now.AddHours(-1), underweightRiskPct: 0.2m, packagingQualityScore: 70m);
        await db.SaveChangesAsync();

        var service = new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()));
        var unstable = JsonSerializer.Serialize(await service.CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None));
        var weakPackaging = JsonSerializer.Serialize(await service.CreateAdviceAsync(new AIFineTuneReviewRequest(badPackagingRun, null, now), CancellationToken.None));

        Assert.Contains("signal_unstable_or_benchmark_not_ready", unstable);
        Assert.Contains("packaging_match_weak", weakPackaging);
    }

    [Fact]
    public async Task PackagingMatcher_UsesP3CountAndAvailableWeights_WhenLoadRecordsAreMissing()
    {
        await using var db = TestDbFactory.NewDb("ai-packaging-weights-only");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        var product = new Product { Id = productId, Code = "BREAD", Name = "Bread", ValuePerUnit = 1.25m, NominalUnitWeightG_P3 = 125m };
        var limits = new ProductProcessLimits { ProductId = productId, PackProductsPerBoxTarget = 2, PackAverageWeightTargetG = 500m, PackAverageWeightMinG = 495m, PackAverageWeightMaxG = 520m };
        var run = new Run { Id = runId, ProductId = productId, StartUtc = start, Status = RunStatus.Running, LineId = "LINE-1" };
        db.Products.Add(product); db.ProductProcessLimits.Add(limits); db.Runs.Add(run);
        db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = start.AddMinutes(15), WeightG = 512m });
        db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = start.AddMinutes(16), WeightG = 511m });
        await db.SaveChangesAsync();

        var result = await new AIPackagingCohortMatcherService(db, Config()).MatchAsync(run, product, limits, start.AddMinutes(10), start.AddMinutes(12), 4, 0, CancellationToken.None);

        Assert.Equal("CountBasedFromP3Complete", result.PackagingStatus);
        Assert.Equal(AICohortMatchingMode.Inferred, result.MatchingMode);
        Assert.False(result.IsPartial);
        Assert.Equal(4, result.MatchedProductCount);
        Assert.Equal(2, result.MatchedBoxCount);
        using var evidence = JsonDocument.Parse(result.MatchJson);
        Assert.Equal("count_based_from_p3_products_per_box", evidence.RootElement.GetProperty("matching").GetString());
        Assert.Equal(2, evidence.RootElement.GetProperty("missingLoadRecords").GetInt32());
    }

    [Fact]
    public async Task PackagingMatcher_UsesOnlyExpectedFullBoxes_InChronologicalOrder()
    {
        await using var db = TestDbFactory.NewDb("ai-packaging-one-to-one-ambiguous");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        var product = new Product { Id = productId, Code = "BREAD", Name = "Bread", ValuePerUnit = 1.25m, NominalUnitWeightG_P3 = 125m };
        var limits = new ProductProcessLimits { ProductId = productId, PackProductsPerBoxTarget = 2, PackAverageWeightTargetG = 500m, PackAverageWeightMinG = 495m, PackAverageWeightMaxG = 520m };
        var run = new Run { Id = runId, ProductId = productId, StartUtc = start, Status = RunStatus.Running, LineId = "LINE-1" };
        db.Products.Add(product); db.ProductProcessLimits.Add(limits); db.Runs.Add(run);
        db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = start.AddMinutes(15), WeightG = 509m }); // previous/ambiguous box in the same inferred window
        db.PackagingLoadEvents.Add(new PackagingLoadEvent { RunId = runId, TsUtc = start.AddMinutes(16), ProductsInBox = 2, TargetProductsInBox = 2 });
        db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = start.AddMinutes(16).AddSeconds(30), WeightG = 512m });
        db.PackagingLoadEvents.Add(new PackagingLoadEvent { RunId = runId, TsUtc = start.AddMinutes(17), ProductsInBox = 2, TargetProductsInBox = 2 });
        db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = start.AddMinutes(17).AddSeconds(30), WeightG = 511m });
        await db.SaveChangesAsync();

        var result = await new AIPackagingCohortMatcherService(db, Config()).MatchAsync(run, product, limits, start.AddMinutes(10), start.AddMinutes(12), 4, 0, CancellationToken.None);

        Assert.Equal("CountBasedFromP3Complete", result.PackagingStatus);
        Assert.Equal(AICohortMatchingMode.Inferred, result.MatchingMode);
        Assert.False(result.IsPartial);
        Assert.Equal(4, result.MatchedProductCount);
        Assert.Equal(2, result.MatchedBoxCount);
        Assert.Equal(510.5m, result.AverageBoxWeightG);
        using var evidence = JsonDocument.Parse(result.MatchJson);
        Assert.Equal(3, evidence.RootElement.GetProperty("totals").GetProperty("totalWeightEventsInRun").GetInt32());
        Assert.Equal(2, evidence.RootElement.GetProperty("selectedWeights").GetArrayLength());
        Assert.Equal(100m, evidence.RootElement.GetProperty("packagingQualityScore").GetDecimal());
    }

    [Fact]
    public async Task FineTuneAdvice_BlocksWhenPackagingEvidenceIsPartialOrAmbiguous()
    {
        await using var db = TestDbFactory.NewDb("ai-finetune-blocks-ambiguous-packaging");
        var (runId, _, now) = SeedFineTuneReadyCohort(db, packagingQualityScore: 70m, matured: true, partial: false, trustRate: 78m);
        await db.SaveChangesAsync();

        var advice = await new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config())).CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);
        var json = JsonSerializer.Serialize(advice);

        Assert.Contains("no_advice", json);
        Assert.Contains("packaging_match_weak", json);
    }


    [Fact]
    public async Task FineTuneAdvice_ReviewOnlyPolicyBlocks_WhenConfiguredForInferredP3Line()
    {
        await using var db = TestDbFactory.NewDb("ai-finetune-p3-review-only-policy");
        var (runId, _, now) = SeedFineTuneReadyCohort(db);
        await db.SaveChangesAsync();

        var cfg = Config(new Dictionary<string, string?> { ["Advisor:FineTune:P3InferredAdvicePolicy"] = "ReviewOnlyWhenP3Inferred" });
        var advice = await new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(cfg))
            .CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);

        var json = JsonSerializer.Serialize(advice);
        Assert.Contains("p3_inferred_review_only_policy", json);
        Assert.Contains("Fine-tuning advice is disabled", json);
    }

    [Fact]
    public async Task FineTuneAdvice_RequiresSufficientVisTimeCountCoverage_ForConservativeInferredP3Policy()
    {
        await using var db = TestDbFactory.NewDb("ai-finetune-vis-sequence-policy");
        var (runId, _, now) = SeedFineTuneReadyCohort(db, visCohortCoveragePct: 45m);
        await db.SaveChangesAsync();

        var advice = await new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()))
            .CreateAdviceAsync(new AIFineTuneReviewRequest(runId, null, now), CancellationToken.None);

        var json = JsonSerializer.Serialize(advice);
        Assert.Contains("vis_cohort_evidence_too_weak", json);
        Assert.Contains("VIS/VIES time-count cohort coverage", json);
    }

    [Fact]
    public async Task FineTuneReview_UsesExplicitCohortId_InsteadOfRunFallback()
    {
        await using var db = TestDbFactory.NewDb("ai-finetune-explicit-cohort-id");
        var (runId, productId, now) = SeedFineTuneReadyCohort(db);
        var selectedId = AddFineTuneReadyCohort(db, runId, productId, now.AddMinutes(-70), now.AddMinutes(-50), trustRate: 88m);
        var fallbackId = AddFineTuneReadyCohort(db, runId, productId, now.AddMinutes(-30), now.AddMinutes(-10), trustRate: 66m);
        await db.SaveChangesAsync();

        var review = await new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()))
            .ReviewAsync(new AIFineTuneReviewRequest(runId, selectedId, now), CancellationToken.None);
        var json = JsonSerializer.Serialize(review);

        Assert.Contains(selectedId.ToString(), json);
        Assert.Contains("explicit_cohort_id", json);
        Assert.DoesNotContain($"selectedCohortFlowWindowId\\\":\\\"{fallbackId}", json);
        Assert.Contains("maturityState", json);
    }

    [Fact]
    public async Task FineTuneAdvice_UsesExplicitCohortId_ForSelectedEvidence()
    {
        await using var db = TestDbFactory.NewDb("ai-finetune-advice-explicit-cohort-id");
        var (runId, productId, now) = SeedFineTuneReadyCohort(db);
        var selectedId = AddFineTuneReadyCohort(db, runId, productId, now.AddMinutes(-70), now.AddMinutes(-50), trustRate: 88m);
        AddFineTuneReadyCohort(db, runId, productId, now.AddMinutes(-30), now.AddMinutes(-10), trustRate: 66m);
        await db.SaveChangesAsync();

        var response = await new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()))
            .CreateAdviceAsync(new AIFineTuneReviewRequest(runId, selectedId, now), CancellationToken.None);
        var json = JsonSerializer.Serialize(response);

        Assert.Contains(selectedId.ToString(), json);
        Assert.Contains("explicit_cohort_id", json);
        Assert.Contains("selectedCohortFlowWindowId", json);
    }

    [Fact]
    public async Task RefreshPartialCohorts_SkipsNotReadyPartial_WhenIncludeNotReadyFalse()
    {
        await using var db = TestDbFactory.NewDb("ai-refresh-skips-not-ready");
        var (runId, productId, now) = SeedFineTuneReadyCohort(db);
        var partialId = AddFineTuneReadyCohort(db, runId, productId, now.AddMinutes(-30), now.AddMinutes(-10), matured: false, partial: true, trustRate: 35m);
        var partial = db.AICohortFlowWindows.Single(x => x.Id == partialId);
        partial.ExpectedDownstreamReadyAtUtc = now.AddMinutes(30);
        await db.SaveChangesAsync();

        var result = await NewCohortService(db).RefreshPartialCohortsAsync(new AICohortMatureRefreshRequest(runId, now, 10, false), CancellationToken.None);
        var json = JsonSerializer.Serialize(result);

        Assert.Contains("refresh_complete", json);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(0, doc.RootElement.GetProperty("refreshedCount").GetInt32());
        Assert.Equal(0, doc.RootElement.GetProperty("refreshed").GetArrayLength());
    }


    [Fact]
    public async Task Latest20_StoresExplicitDataQualityScore_ForPilotReadiness()
    {
        await using var db = TestDbFactory.NewDb("ai-data-quality-score");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false, pieceCount: 6);
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Contains("dataQuality", cohort.EvidenceJson);
        Assert.Contains("score", cohort.EvidenceJson);
        Assert.Contains("packagingQualityScore", cohort.EvidenceJson);
        Assert.Contains("stationScores", cohort.EvidenceJson);
    }

    [Fact]
    public async Task FineTuneNoAdviceAnalytics_GroupsBlockedAdviceReasons_ForPilotReadiness()
    {
        await using var db = TestDbFactory.NewDb("ai-no-advice-analytics");
        var (runId, productId, now) = SeedFineTuneReadyCohort(db, matured: false, partial: true, trustRate: 30m);
        var cohort = db.AICohortFlowWindows.Single();
        db.AIFineTuneRecommendations.Add(new AIFineTuneRecommendation
        {
            CohortFlowWindowId = cohort.Id,
            RunId = runId,
            ProductId = productId,
            AdviceAvailable = false,
            NoAdviceReason = "cohort_partial",
            Problem = "No fine-tuning advice generated",
            ProbableCause = "partial evidence",
            TrustRate = 30m,
            RecommendationCreatedAtUtc = now,
            AdvisoryOnly = true,
            ApprovalRequired = true
        });
        await db.SaveChangesAsync();

        var analytics = await new AIFineTuneRecommendationService(db, new AIFineTunePredictionService(Config()))
            .GetNoAdviceAnalyticsAsync(new AICohortHistoryRequest(runId, productId, 50), CancellationToken.None);
        var json = JsonSerializer.Serialize(analytics);

        Assert.Contains("cohort_partial", json);
        Assert.Contains("No-advice analytics", json);
        Assert.Contains("advisoryOnly", json);
    }



    [Fact]
    public async Task Latest20_RowLaneUniformity_UsesDimensionsNotEstimatedWeight()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-row-dimensions");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false, pieceCount: 6);
        foreach (var ev in db.MeasurementEvents.Where(x => x.Point == PointCode.P2 && x.PosInRow == 3))
        {
            ev.WidthMm = 18;
            ev.VolumeMm3 = ev.LengthMm * ev.WidthMm * ev.HeightMm;
        }
        await db.SaveChangesAsync();

        var service = NewCohortService(db);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Contains("dimensionUniformity", cohort.RowBalanceJson);
        Assert.Contains("averageVolumeMm3", cohort.RowBalanceJson);
        Assert.Contains("ROW_LANE_DIMENSION_IMBALANCE", cohort.AlertJson);
    }

    [Fact]
    public async Task Latest20_P3Compliance_UsesDimensionalMasterdata_NotEstimatedWeight()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-p3-dimensions");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false, pieceCount: 6);
        var tol = db.ProductTolerances.Single(x => x.Point == PointCode.P3);
        tol.WeightMinG = 1;
        tol.WeightMaxG = 10000;
        tol.WidthMinMm = 9;
        tol.WidthMaxMm = 11;
        tol.LengthMinMm = 19;
        tol.LengthMaxMm = 21;
        tol.HeightMinMm = 4;
        tol.HeightMaxMm = 6;
        var firstP3 = db.MeasurementEvents.First(x => x.Point == PointCode.P3);
        firstP3.WidthMm = 18;
        firstP3.VolumeMm3 = firstP3.LengthMm * firstP3.WidthMm * firstP3.HeightMm;
        await db.SaveChangesAsync();

        var service = NewCohortService(db);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(1, cohort.P3RejectCount);
        Assert.Contains("P3 compliance is based on masterdata dimensions/volume only", cohort.EvidenceJson);
        Assert.Contains("P3_DIMENSIONS_OUT_OF_MASTERDATA", cohort.AlertJson);
    }

    [Fact]
    public async Task PackagingMatchAudit_IsVersionedAndKeepsOneCurrentAttempt_OnRefresh()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-packaging-audit-versioned");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false, pieceCount: 8);
        await db.SaveChangesAsync();

        var service = NewCohortService(db);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        await service.CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);

        var cohort = await db.AICohortFlowWindows.SingleAsync();
        var matches = await db.AICohortPackagingMatches.Where(x => x.CohortFlowWindowId == cohort.Id).OrderBy(x => x.AttemptNo).ToListAsync();
        Assert.Equal(2, matches.Count);
        Assert.Single(matches.Where(x => x.IsCurrent));
        Assert.Equal(1, matches[0].AttemptNo);
        Assert.Equal(2, matches[1].AttemptNo);
        Assert.NotNull(matches[0].SupersededAtUtc);
    }

    [Fact]
    public async Task PackagingLossValue_IsKnownComponentsOnly_WhenRejectValueIsUnavailable()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-known-loss-only");
        var (runId, now) = SeedCohort(db, strictP3: false, underweightBox: false, pieceCount: 8);
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);

        var cohort = await db.AICohortFlowWindows.SingleAsync();
        Assert.NotNull(cohort.KnownPackagingLossValue);
        Assert.Null(cohort.NetPackagingLossValue);
        Assert.Equal("partial_known_components_only", cohort.PackagingLossValueCompleteness);
        using var doc = JsonDocument.Parse(cohort.PackagingMatchJson);
        Assert.Equal("partial_known_components_only", doc.RootElement.GetProperty("losses").GetProperty("valueCompleteness").GetString());
    }

    [Fact]
    public void RowBalance_UsesRowAndPositionCoordinate_NotOnlyPosition()
    {
        var rowService = new AIRowBalanceAnalysisService();
        var runId = Guid.NewGuid();
        var t = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        var p2 = new List<MeasurementEvent>
        {
            Measurement(runId, PointCode.P2, t.AddSeconds(1), 1, row: 1, pos: 1, weight: 110m),
            Measurement(runId, PointCode.P2, t.AddSeconds(2), 2, row: 2, pos: 1, weight: 140m),
            Measurement(runId, PointCode.P2, t.AddSeconds(3), 3, row: 1, pos: 2, weight: 125m),
            Measurement(runId, PointCode.P2, t.AddSeconds(4), 4, row: 2, pos: 2, weight: 126m)
        };

        var json = rowService.Analyze(Array.Empty<MeasurementEvent>(), p2, Array.Empty<MeasurementEvent>());
        using var evidence = JsonDocument.Parse(json);
        Assert.Equal("RowIndex + PosInRow", evidence.RootElement.GetProperty("physicalCoordinateGrouping").GetString());
        Assert.Contains("R1:P1", json);
        Assert.Contains("R2:P1", json);
    }

    [Fact]
    public async Task Summary_DoesNotCountEmptySevereFlags_AsDataQualityWarning()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-summary-severe-flags-empty");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        db.Products.Add(new Product { Id = productId, Code = "BREAD", Name = "Bread" });
        db.Runs.Add(new Run { Id = runId, ProductId = productId, StartUtc = DateTime.UtcNow.AddHours(-1), Status = RunStatus.Running });
        db.AICohortFlowWindows.Add(new AICohortFlowWindow
        {
            RunId = runId,
            ProductId = productId,
            BucketStartUtc = DateTime.UtcNow.AddMinutes(-20),
            BucketEndUtc = DateTime.UtcNow,
            P1Count = 10,
            EvidenceJson = JsonSerializer.Serialize(new { dataQuality = new { severeFlags = Array.Empty<string>(), warnings = Array.Empty<string>() } }),
            AlertJson = "[]",
            PackagingMatchJson = JsonSerializer.Serialize(new { status = "MatchedTimeCountInferred", packagingQualityScore = 98m }),
            Source = "test"
        });
        await db.SaveChangesAsync();

        var summary = await NewCohortService(db).GetSummaryAsync(CancellationToken.None);
        var json = JsonSerializer.Serialize(summary);
        Assert.Contains("\"cohortsWithWarnings\":0", json);
    }


    [Fact]
    public async Task Latest20_AcceptedModel_UsesP1P2VisP3Counts_AndPackagingBoxesFromP3Count()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-accepted-model-500-350");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        var now = start.AddMinutes(10);
        db.Products.Add(new Product { Id = productId, Code = "BREAD", Name = "Bread", ValuePerUnit = 1.25m, NominalUnitWeightG_P3 = 100m, VisToP3Minutes = 5 });
        db.ProductProcessLimits.Add(new ProductProcessLimits { ProductId = productId, PackProductsPerBoxTarget = 5, PackAverageWeightTargetG = 500m, PackAverageWeightMinG = 495m, PackAverageWeightMaxG = 520m, ProductsPerHourTarget = 1500m, ProductsPerHourMin = 1000m, ProductsPerHourMax = 2000m });
        db.Runs.Add(new Run { Id = runId, ProductId = productId, StartUtc = start, Status = RunStatus.Running, LineId = "LINE-1" });

        for (var i = 1; i <= 500; i++)
        {
            var ts = start.AddSeconds(i);
            db.MeasurementEvents.Add(Measurement(runId, PointCode.P1, ts, i, row: (i - 1) / 5 + 1, pos: (i - 1) % 5 + 1, weight: 100m));
            db.MeasurementEvents.Add(Measurement(runId, PointCode.P2, ts.AddMinutes(3), i, row: (i - 1) / 5 + 1, pos: (i - 1) % 5 + 1, weight: 101m));
            var shuffledPiece = ((i * 3) % 500) + 1;
            db.VisualDefectEvents.Add(new VisualDefectEvent { RunId = runId, TsUtc = start.AddMinutes(7).AddSeconds(i), PieceSeqIndex = shuffledPiece, IsDefect = i <= 10, DefectType = i <= 10 ? "SHAPE" : "OK" });
        }
        for (var i = 1; i <= 350; i++)
            db.MeasurementEvents.Add(Measurement(runId, PointCode.P3, start.AddMinutes(12).AddSeconds(31 + i), 1000 + i, row: null, pos: null, weight: 102m));
        for (var b = 0; b < 70; b++)
            db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = start.AddMinutes(30).AddSeconds(b * 5), WeightG = 512m });
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(500, cohort.P1Count);
        Assert.Equal(500, cohort.P2Count);
        Assert.Equal(500, cohort.VisTotalCount);
        Assert.Equal(10, cohort.VisDefectCount);
        Assert.Equal(350, cohort.P3Count);
        Assert.Equal(150, cohort.ManualSortLossEstimate);
        Assert.Equal(70, cohort.PackagingMatchedBoxCount);
        Assert.Equal(350, cohort.PackagingMatchedProductCount);
        Assert.Equal(512m, cohort.AverageBoxWeightG);
        Assert.Contains("count_based_from_p3_products_per_box", cohort.PackagingMatchJson);
        Assert.Contains("expectedFullBoxCount", cohort.PackagingMatchJson);
        Assert.Contains("10-minute P1 cohort", cohort.EvidenceJson);
    }

    [Fact]
    public async Task Latest20_AcceptedModel_ReportsLooseProducts_WhenP3CountDoesNotCloseFullBox()
    {
        await using var db = TestDbFactory.NewDb("ai-cohort-accepted-model-loose-products");
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        var now = start.AddMinutes(10);
        db.Products.Add(new Product { Id = productId, Code = "BREAD", Name = "Bread", ValuePerUnit = 1.25m, NominalUnitWeightG_P3 = 100m, VisToP3Minutes = 5 });
        db.ProductProcessLimits.Add(new ProductProcessLimits { ProductId = productId, PackProductsPerBoxTarget = 5, PackAverageWeightTargetG = 500m, PackAverageWeightMinG = 495m, PackAverageWeightMaxG = 520m });
        db.Runs.Add(new Run { Id = runId, ProductId = productId, StartUtc = start, Status = RunStatus.Running, LineId = "LINE-1" });
        for (var i = 1; i <= 500; i++)
        {
            var ts = start.AddSeconds(i);
            db.MeasurementEvents.Add(Measurement(runId, PointCode.P1, ts, i, row: 1, pos: ((i - 1) % 5) + 1, weight: 100m));
            db.MeasurementEvents.Add(Measurement(runId, PointCode.P2, ts.AddMinutes(3), i, row: 1, pos: ((i - 1) % 5) + 1, weight: 101m));
            db.VisualDefectEvents.Add(new VisualDefectEvent { RunId = runId, TsUtc = start.AddMinutes(7).AddSeconds(i), PieceSeqIndex = i, IsDefect = false, DefectType = "OK" });
        }
        for (var i = 1; i <= 353; i++)
            db.MeasurementEvents.Add(Measurement(runId, PointCode.P3, start.AddMinutes(12).AddSeconds(31 + i), 1000 + i, row: null, pos: null, weight: 102m));
        for (var b = 0; b < 70; b++)
            db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = start.AddMinutes(30).AddSeconds(b * 5), WeightG = 512m });
        await db.SaveChangesAsync();

        await NewCohortService(db).CreateOrUpdateLatest20Async(new AICohortReviewRequest(runId, now, true), CancellationToken.None);
        var cohort = db.AICohortFlowWindows.Single();

        Assert.Equal(353, cohort.P3Count);
        Assert.Equal(147, cohort.ManualSortLossEstimate);
        Assert.Equal(70, cohort.PackagingMatchedBoxCount);
        Assert.Equal(350, cohort.PackagingMatchedProductCount);
        Assert.Contains("remainingLooseProducts", cohort.PackagingMatchJson);
        Assert.Contains("loose products", cohort.PackagingMatchJson);
    }

    private static AICohortFlowWindowService NewCohortService(AppDbContext db)
    {
        var cfg = Config();
        var matcher = new AIPackagingCohortMatcherService(db, cfg);
        var rows = new AIRowBalanceAnalysisService();
        var benchmarks = new AICohortBenchmarkService(db);
        return new AICohortFlowWindowService(db, cfg, matcher, rows, benchmarks, new AIFineTunePredictionService(cfg));
    }

    private static IConfiguration Config(Dictionary<string, string?>? overrides = null)
    {
        var values = new Dictionary<string, string?>
        {
        ["Advisor:Cohort:WindowMinutes"] = "10",
        ["Advisor:Cohort:P1ToVisDelayMinutes"] = "7",
        ["Advisor:Cohort:P1ToP3DelayMinutes"] = "10",
        ["Advisor:Cohort:P3ToPackagingDelayMinutes"] = "5",
        ["Advisor:Cohort:PackagingSearchWindowMinutes"] = "20",
        ["Advisor:Cohort:PackagingWeightPairingToleranceSeconds"] = "120",
        ["Advisor:FineTune:MaxAdjustmentStepPct"] = "0.5",
        ["Advisor:FineTune:MaxLineSpeedChangePct"] = "1",
        ["Advisor:FineTune:MaxTemperatureChangeC"] = "1",
        ["Advisor:FineTune:MaxProofingTimeChangeMinutes"] = "2",
        ["Advisor:FineTune:MaxWeightTargetChangeG"] = "3",
        ["Advisor:FineTune:MinMinutesBetweenSimilarAdvice"] = "20",
        ["Advisor:FineTune:HysteresisDeadbandPct"] = "0.2",
        ["Advisor:FineTune:PackagingSafetyMarginG"] = "2",
        ["Advisor:FineTune:MaxUnderweightRiskPctAllowed"] = "1",
        ["Advisor:FineTune:MinimumTrustRateForAdvice"] = "65",
        ["Advisor:FineTune:MinimumPackagingQualityScoreForAdvice"] = "90",
        ["Advisor:FineTune:MinimumP3InferenceQualityScoreForAdvice"] = "85",
        ["Advisor:FineTune:MinimumVisCohortCoveragePctForAdvice"] = "80",
        ["Advisor:FineTune:P3InferredAdvicePolicy"] = "ConservativeAdviceAllowed",
        ["Advisor:FineTune:MinimumStableCohortsForAdvice"] = "3"
        };
        if (overrides != null)
            foreach (var kv in overrides) values[kv.Key] = kv.Value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static (Guid RunId, Guid ProductId, DateTime NowUtc) SeedFineTuneReadyCohort(AppDbContext db, decimal underweightRiskPct = 0m, bool stableSignal = true, decimal packagingQualityScore = 98m, bool matured = true, bool partial = false, decimal trustRate = 78m, decimal visCohortCoveragePct = 98m, string visMatching = "time_count_cohort_fast_flow", decimal p3InferenceQualityScore = 92m)
    {
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var now = new DateTime(2026, 5, 16, 12, 0, 0, DateTimeKind.Utc);
        db.Products.Add(new Product { Id = productId, Code = "BREAD", Name = "Bread", ValuePerUnit = 1.25m, NominalUnitWeightG_P3 = 125m, VisToP3Minutes = 10 });
        db.ProductProcessLimits.Add(new ProductProcessLimits { ProductId = productId, PackProductsPerBoxTarget = 2, PackAverageWeightTargetG = 500m, PackAverageWeightMinG = 495m, PackAverageWeightMaxG = 520m, ProductsPerHourTarget = 600m, ProductsPerHourMin = 300m, ProductsPerHourMax = 900m });
        db.Runs.Add(new Run { Id = runId, ProductId = productId, StartUtc = now.AddHours(-2), Status = RunStatus.Running, LineId = "LINE-1" });
        AddFineTuneReadyCohort(db, runId, productId, now.AddMinutes(-90), now.AddMinutes(-80), underweightRiskPct, stableSignal, packagingQualityScore, matured, partial, trustRate, visCohortCoveragePct, visMatching, p3InferenceQualityScore);
        db.SaveChanges();
        return (runId, productId, now);
    }

    private static Guid AddFineTuneReadyCohort(AppDbContext db, Guid runId, Guid productId, DateTime bucketStart, DateTime bucketEnd, decimal underweightRiskPct = 0m, bool stableSignal = true, decimal packagingQualityScore = 98m, bool matured = true, bool partial = false, decimal trustRate = 78m, decimal visCohortCoveragePct = 98m, string visMatching = "time_count_cohort_fast_flow", decimal p3InferenceQualityScore = 92m)
    {
        var id = Guid.NewGuid();
        db.AICohortFlowWindows.Add(new AICohortFlowWindow
        {
            Id = id,
            RunId = runId,
            ProductId = productId,
            BucketStartUtc = bucketEnd.AddMinutes(-10),
            BucketEndUtc = bucketEnd,
            WindowMinutes = 10,
            P1Count = 120,
            P2Count = 120,
            VisTotalCount = 118,
            VisDefectCount = 1,
            VisDefectRatePct = 0.83m,
            P3Count = 110,
            P3RejectCount = 0,
            P3RejectRatePct = 0m,
            PackagingMatchedProductCount = 110,
            PackagingMatchedBoxCount = 55,
            AverageBoxWeightG = 512m,
            MinimumBoxWeightG = 500m,
            UnderweightBoxCount = 0,
            UnderweightRiskPct = underweightRiskPct,
            GiveawayKg = 0.66m,
            NetPackagingLossValue = 8.25m,
            ProductsPerHour = 360m,
            SellableProductsPerHour = 354m,
            DataCompletenessScore = 95m,
            TrustRate = trustRate,
            TrustExplanation = "Mature trusted cohort with conservative inferred packaging matching.",
            MatchingMode = packagingQualityScore >= 90m ? AICohortMatchingMode.Inferred : AICohortMatchingMode.Partial,
            IsMatured = matured,
            IsPartial = partial,
            ExpectedDownstreamReadyAtUtc = bucketEnd.AddMinutes(60),
            PackagingMatchJson = JsonSerializer.Serialize(new { status = packagingQualityScore >= 90m ? "MatchedTimeCountInferred" : "PartialAmbiguous", mode = packagingQualityScore >= 90m ? "Inferred" : "Partial", packagingQualityScore, pairingCoveragePct = packagingQualityScore, coveragePct = packagingQualityScore }),
            BenchmarkComparisonJson = JsonSerializer.Serialize(new { signalStability = new { isStable = stableSignal, sampleCount = stableSignal ? 3 : 2, explanation = stableSignal ? "Stable" : "Unstable" }, warnings = stableSignal ? Array.Empty<string>() : new[] { "unstable_signal" } }),
            EvidenceJson = JsonSerializer.Serialize(new { dataQuality = new { warnings = Array.Empty<string>(), p3InferenceQualityScore }, vis = new { matching = visMatching, cohortCoveragePct = visCohortCoveragePct }, p3 = new { inference = new { qualityScore = p3InferenceQualityScore, status = "P3_PLAUSIBLE_INFERRED_WINDOW", warnings = Array.Empty<string>() } }, advisoryOnly = true }),
            AlertJson = stableSignal ? "[]" : "[{\"code\":\"UNSTABLE_SIGNAL\"}]"
        });
        db.SaveChanges();
        return id;
    }

    private static (Guid RunId, DateTime NowUtc) SeedCohort(AppDbContext db, bool strictP3, bool underweightBox, bool leftSideSmall = false, bool addPackaging = true, int pieceCount = 4)
    {
        var productId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var start = new DateTime(2026, 5, 16, 8, 0, 0, DateTimeKind.Utc);
        var now = start.AddMinutes(10);
        var product = new Product { Id = productId, Code = "BREAD", Name = "Bread", ValuePerUnit = 1.25m, NominalUnitWeightG_P3 = 125m, VisToP3Minutes = 3 };
        db.Products.Add(product);
        db.ProductProcessLimits.Add(new ProductProcessLimits
        {
            ProductId = productId,
            PackProductsPerBoxTarget = 2,
            PackAverageWeightTargetG = 500m,
            PackAverageWeightMinG = 495m,
            PackAverageWeightMaxG = 520m,
            ProductsPerHourTarget = 600m,
            ProductsPerHourMin = 300m,
            ProductsPerHourMax = 900m
        });
        db.ProductTolerances.Add(new ProductTolerance { ProductId = productId, Point = PointCode.P3, WeightMinG = 110m, WeightMaxG = 140m });
        db.Runs.Add(new Run { Id = runId, ProductId = productId, StartUtc = start, Status = RunStatus.Running, LineId = "LINE-1" });

        for (var i = 1; i <= pieceCount; i++)
        {
            var rowWeight = leftSideSmall && i <= 2 ? 115m : 125m;
            var p1 = Measurement(runId, PointCode.P1, start.AddMinutes(i - 0.25), i, row: 1, pos: i, weight: rowWeight);
            var p2 = Measurement(runId, PointCode.P2, start.AddMinutes(5 + i - 0.25), i, row: 1, pos: i, weight: rowWeight);
            if (leftSideSmall && i <= 2)
            {
                p1.WidthMm = p2.WidthMm = 8m;
                p1.VolumeMm3 = p2.VolumeMm3 = 800m;
            }
            db.MeasurementEvents.AddRange(p1, p2);
            db.VisualDefectEvents.Add(new VisualDefectEvent { RunId = runId, TsUtc = start.AddMinutes(7 + i - 0.25), PieceSeqIndex = i, IsDefect = i == 2, DefectType = i == 2 ? "SHAPE" : "OK" });
            var p3Piece = strictP3 ? i : i + 100;
            db.MeasurementEvents.Add(Measurement(runId, PointCode.P3, start.AddMinutes(10 + i - 0.25), p3Piece, row: null, pos: null, weight: 126m));
        }
        if (addPackaging)
        {
            var boxCount = pieceCount / 2;
            for (var b = 0; b < boxCount; b++)
            {
                var productsInBox = Math.Min(2, pieceCount - b * 2);
                var ts = start.AddMinutes(25 + b);
                db.PackagingLoadEvents.Add(new PackagingLoadEvent { RunId = runId, TsUtc = ts, ProductsInBox = productsInBox, TargetProductsInBox = 2 });
                db.PackagingWeightEvents.Add(new PackagingWeightEvent { RunId = runId, TsUtc = ts, WeightG = underweightBox && b == 0 ? 492m : 512m });
            }
        }
        db.SaveChanges();
        return (runId, now);
    }

    private static MeasurementEvent Measurement(Guid runId, PointCode point, DateTime ts, int piece, int? row, int? pos, decimal weight) => new()
    {
        RunId = runId,
        Point = point,
        TsUtc = ts,
        PieceSeqIndex = piece,
        RowIndex = row,
        PosInRow = pos,
        WidthMm = 10,
        LengthMm = 20,
        HeightMm = 5,
        VolumeMm3 = 1000,
        EstimatedWeightG = weight,
        PieceUid = $"{point}-{piece}"
    };
}

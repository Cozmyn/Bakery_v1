using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Data;

public static class AIAdvisorModelBuilderExtensions
{
    public static void ConfigureAIAdvisorModels(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AIRunFeatureSnapshot>(e =>
        {
            e.ToTable("AI_RunFeatureSnapshots");
            e.HasIndex(x => x.RunId).IsUnique();
            e.HasIndex(x => new { x.ProductId, x.RunStartUtc });
            e.HasIndex(x => new { x.ProductId, x.RecipeId, x.LineId, x.ShiftCode });
            e.Property(x => x.QuantityBasisJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProductId, x.SellableQuantityBasis, x.RunStartUtc });
            e.HasOne(x => x.Run).WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AILiveWindowFeature>(e =>
        {
            e.ToTable("AI_LiveWindowFeatures");
            e.HasIndex(x => new { x.RunId, x.WindowStartUtc, x.WindowEndUtc }).IsUnique();
            e.HasIndex(x => new { x.ProductId, x.WindowStartUtc });
            e.HasOne(x => x.Run).WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIProductBenchmark>(e =>
        {
            e.ToTable("AI_ProductBenchmarks");
            e.Property(x => x.ConfidenceLevel).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.ProductId, x.RecipeId, x.LineId, x.ShiftCode, x.MetricCode, x.SegmentId, x.ValidFromUtc });
            e.HasIndex(x => new { x.ProductId, x.MetricCode, x.ValidToUtc });
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIDeviationEvent>(e =>
        {
            e.ToTable("AI_DeviationEvents");
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.Property(x => x.ReliabilityStatus).HasMaxLength(60);
            e.Property(x => x.BenchmarkGateStatus).HasMaxLength(80);
            e.Property(x => x.DataQualityStatus).HasMaxLength(80);
            e.Property(x => x.DecisionPolicyStatus).HasMaxLength(80);
            e.HasIndex(x => new { x.ReliabilityStatus, x.DecisionPolicyStatus, x.DetectedAtUtc });
            e.HasIndex(x => x.DedupeKey).HasDatabaseName("IX_AI_DeviationEvents_DedupeKey");
            e.HasIndex(x => x.DedupeKey)
                .IsUnique()
                .HasDatabaseName("UX_AI_DeviationEvents_Active_DedupeKey")
                .HasFilter("\"Status\" IN ('Open','Acknowledged') AND COALESCE(\"DedupeKey\", '') <> ''");
            e.HasIndex(x => new { x.RunId, x.Status, x.DetectedAtUtc });
            e.HasIndex(x => new { x.ProductId, x.MetricCode, x.DetectedAtUtc });
            e.HasOne(x => x.Run).WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.LiveWindowFeature).WithMany().HasForeignKey(x => x.LiveWindowFeatureId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.ProductBenchmark).WithMany().HasForeignKey(x => x.ProductBenchmarkId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AIRootCauseCandidate>(e =>
        {
            e.ToTable("AI_RootCauseCandidates");
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(60);
            e.Property(x => x.ConfidenceLevel).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.RecommendedActionType).HasConversion<string>().HasMaxLength(60);
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.Property(x => x.ReliabilityStatus).HasMaxLength(40);
            e.Property(x => x.BenchmarkGateStatus).HasMaxLength(80);
            e.Property(x => x.RootCauseScoringVersion).HasMaxLength(40);
            e.Property(x => x.DataQualityStatus).HasMaxLength(40);
            e.Property(x => x.DecisionPolicyStatus).HasMaxLength(60);
            e.HasIndex(x => new { x.DeviationEventId, x.IsCurrent, x.Rank });
            e.HasIndex(x => new { x.DeviationEventId, x.CandidateBatchVersion });
            e.HasIndex(x => new { x.RequiresMoreEvidence, x.HumanReviewRequired, x.CreatedAtUtc });
            e.HasIndex(x => new { x.DeviationEventId, x.IsSuperseded, x.CandidateBatchVersion });
            e.HasIndex(x => x.CandidateBatchId);
            e.HasOne(x => x.DeviationEvent).WithMany().HasForeignKey(x => x.DeviationEventId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIRecommendation>(e =>
        {
            e.ToTable("AI_Recommendations");
            e.Property(x => x.ActionType).HasConversion<string>().HasMaxLength(60);
            e.Property(x => x.RiskLevel).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ConfidenceLevel).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.Property(x => x.StructuredActionsJson).HasColumnType("jsonb");
            e.Property(x => x.PracticalMeasureJson).HasColumnType("jsonb");
            e.Property(x => x.ReliabilityStatus).HasMaxLength(40);
            e.Property(x => x.BenchmarkGateStatus).HasMaxLength(80);
            e.Property(x => x.DataQualityStatus).HasMaxLength(40);
            e.Property(x => x.DecisionPolicyStatus).HasMaxLength(60);
            e.HasIndex(x => new { x.ReliabilityStatus, x.RecommendationCreatedAtUtc });
            e.HasIndex(x => new { x.RequiresMoreEvidence, x.HumanReviewRequired, x.RecommendationCreatedAtUtc });
            e.HasIndex(x => new { x.RunId, x.Status, x.RecommendationCreatedAtUtc });
            e.HasIndex(x => new { x.RequiresMoreEvidence, x.HumanReviewRequired, x.BlocksActionableRecommendation });
            e.HasIndex(x => new { x.BenchmarkGateStatus, x.DataQualityStatus, x.DecisionPolicyStatus });
            e.HasIndex(x => new { x.ProductId, x.Status, x.RecommendationCreatedAtUtc });
            e.HasIndex(x => new { x.PracticalAdviceAvailable, x.FeedbackAllowed, x.RecommendationCreatedAtUtc });
            e.HasIndex(x => new { x.SuggestedParameter, x.RecommendationCreatedAtUtc });
            e.HasOne(x => x.DeviationEvent).WithMany().HasForeignKey(x => x.DeviationEventId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Run).WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIRecommendationFeedback>(e =>
        {
            e.ToTable("AI_RecommendationFeedback");
            e.HasIndex(x => new { x.RecommendationId, x.FeedbackAtUtc });
            e.HasIndex(x => new { x.SpecialistRole, x.FeedbackOutcome, x.FeedbackAtUtc });
            e.HasIndex(x => new { x.FeedbackType, x.FeedbackAtUtc });
            e.HasOne(x => x.Recommendation).WithMany().HasForeignKey(x => x.RecommendationId).OnDelete(DeleteBehavior.Cascade);
        });


        modelBuilder.Entity<AIRecommendationWorkflowAudit>(e =>
        {
            e.ToTable("AI_RecommendationWorkflowAudit");
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RecommendationId, x.TransitionedAtUtc });
            e.HasIndex(x => new { x.Actor, x.TransitionedAtUtc });
            e.HasIndex(x => new { x.TransitionType, x.TransitionedAtUtc });
            e.HasOne(x => x.Recommendation).WithMany().HasForeignKey(x => x.RecommendationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIRecommendationOutcome>(e =>
        {
            e.ToTable("AI_RecommendationOutcomes");
            e.HasIndex(x => new { x.RecommendationId, x.MetricCode, x.MeasuredAtUtc });
            e.HasOne(x => x.Recommendation).WithMany().HasForeignKey(x => x.RecommendationId).OnDelete(DeleteBehavior.Cascade);
        });


        modelBuilder.Entity<AICohortFlowWindow>(e =>
        {
            e.ToTable("AI_CohortFlowWindows");
            e.Property(x => x.MatchingMode).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.Property(x => x.RowBalanceJson).HasColumnType("jsonb");
            e.Property(x => x.PackagingMatchJson).HasColumnType("jsonb");
            e.Property(x => x.BenchmarkComparisonJson).HasColumnType("jsonb");
            e.Property(x => x.PredictionJson).HasColumnType("jsonb");
            e.Property(x => x.DominantProblemCode).HasMaxLength(80);
            e.Property(x => x.DominantProblemSummary).HasMaxLength(220);
            e.Property(x => x.ReliabilityStatus).HasMaxLength(80);
            e.Property(x => x.BenchmarkGateStatus).HasMaxLength(80);
            e.Property(x => x.DataQualityStatus).HasMaxLength(80);
            e.Property(x => x.DecisionPolicyStatus).HasMaxLength(80);
            e.Property(x => x.DominantPriority).HasMaxLength(80);
            e.Property(x => x.NoAdviceReasonCode).HasMaxLength(160);
            e.Property(x => x.DecisionPriorityJson).HasColumnType("jsonb");
            e.Property(x => x.AlertJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RunId, x.BucketStartUtc, x.BucketEndUtc }).IsUnique();
            e.HasIndex(x => new { x.ProductId, x.BucketStartUtc });
            e.HasIndex(x => new { x.RunId, x.PieceSeqStart, x.PieceSeqEnd });
            e.HasIndex(x => new { x.ProductId, x.InferredPackagedSellableProductsPerHour, x.BucketEndUtc });
            e.HasIndex(x => new { x.ProductId, x.KnownPackagingLossValue, x.BucketEndUtc });
            e.HasIndex(x => new { x.ProductId, x.DominantProblemCode, x.BucketEndUtc });
            e.HasIndex(x => new { x.DataQualityStatus, x.DecisionPolicyStatus, x.BucketEndUtc });
            e.HasIndex(x => new { x.DominantPriority, x.BucketEndUtc });
            e.HasOne(x => x.Run).WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AICohortPackagingMatch>(e =>
        {
            e.ToTable("AI_CohortPackagingMatches");
            e.Property(x => x.MatchingMode).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.MatchJson).HasColumnType("jsonb");
            e.HasIndex(x => x.CohortFlowWindowId).IsUnique().HasFilter("\"IsCurrent\" = TRUE");
            e.HasIndex(x => new { x.CohortFlowWindowId, x.AttemptNo }).IsUnique();
            e.HasIndex(x => new { x.RunId, x.EstimatedPackagingStartUtc });
            e.HasOne(x => x.CohortFlowWindow).WithMany().HasForeignKey(x => x.CohortFlowWindowId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIFineTuneRecommendation>(e =>
        {
            e.ToTable("AI_FineTuneRecommendations");
            e.Property(x => x.CurrentJson).HasColumnType("jsonb");
            e.Property(x => x.SuggestionJson).HasColumnType("jsonb");
            e.Property(x => x.ExpectedAfterAdjustmentJson).HasColumnType("jsonb");
            e.Property(x => x.DeltaJson).HasColumnType("jsonb");
            e.Property(x => x.LimitationsJson).HasColumnType("jsonb");
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RunId, x.RecommendationCreatedAtUtc });
            e.HasIndex(x => new { x.ProductId, x.AdviceAvailable, x.RecommendationCreatedAtUtc });
            e.HasIndex(x => new { x.DataQualityStatus, x.DecisionPolicyStatus, x.RecommendationCreatedAtUtc });
            e.HasOne(x => x.CohortFlowWindow).WithMany().HasForeignKey(x => x.CohortFlowWindowId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Run).WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIDataQualityIssue>(e =>
        {
            e.ToTable("AI_DataQualityIssues");
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RunId, x.Status, x.ObservedAtUtc });
            e.HasIndex(x => new { x.ProductId, x.IssueCode, x.ObservedAtUtc });
            e.HasOne(x => x.Run).WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.LiveWindowFeature).WithMany().HasForeignKey(x => x.LiveWindowFeatureId).OnDelete(DeleteBehavior.SetNull);
        });


        modelBuilder.Entity<AICohortFeatureVector>(e =>
        {
            e.ToTable("AI_CohortFeatureVectors");
            e.Property(x => x.DecisionPriorityJson).HasColumnType("jsonb");
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.Property(x => x.LineModelVersion).HasMaxLength(80);
            e.Property(x => x.ActionReadinessStatus).HasMaxLength(80);
            e.Property(x => x.DecisionPolicyStatus).HasMaxLength(80);
            e.Property(x => x.DataQualityStatus).HasMaxLength(80);
            e.HasIndex(x => new { x.RunId, x.P1StartUtc, x.P1EndUtc }).IsUnique();
            e.HasIndex(x => new { x.ProductId, x.LineId, x.P1StartUtc });
            e.HasIndex(x => new { x.ProductId, x.RecipeId, x.LineId, x.ProductsPerBox, x.DataQualityStatus });
            e.HasIndex(x => new { x.DominantProblemCode, x.P1EndUtc });
            e.HasIndex(x => new { x.RecommendationAllowed, x.P1EndUtc });
            e.HasIndex(x => x.LlamaReasoningTraceId);
            e.HasOne(x => x.Run).WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIProductP1P2Match>(e =>
        {
            e.ToTable("AI_ProductP1P2Matches");
            e.HasIndex(x => new { x.CohortId, x.ProductSeqInCohort }).IsUnique();
            e.HasIndex(x => new { x.CohortId, x.RowIndex, x.PosInRow });
            e.HasIndex(x => new { x.CohortId, x.IsOutlier });
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIRowPositionFeatureVector>(e =>
        {
            e.ToTable("AI_RowPositionFeatureVectors");
            e.HasIndex(x => new { x.CohortId, x.PointCode, x.RowIndex, x.PosInRow }).IsUnique();
            e.HasIndex(x => new { x.CohortId, x.SideGroup });
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIMinuteProcessFeatureVector>(e =>
        {
            e.ToTable("AI_MinuteProcessFeatureVectors");
            e.HasIndex(x => new { x.RunId, x.MinuteUtc, x.StageCode, x.MetricCode });
            e.HasIndex(x => new { x.CohortId, x.StageCode, x.MetricCode, x.MinuteUtc }).IsUnique();
            e.HasIndex(x => new { x.ProductId, x.MetricCode, x.MinuteUtc });
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AIProcessStageFeatureVector>(e =>
        {
            e.ToTable("AI_ProcessStageFeatureVectors");
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.CohortId, x.StageCode, x.MetricCode }).IsUnique();
            e.HasIndex(x => new { x.StageCode, x.MetricCode, x.DataQualityStatus });
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AIHistoricalSensitivityModel>(e =>
        {
            e.ToTable("AI_HistoricalSensitivityModels");
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ProductId, x.RecipeId, x.LineId, x.StageCode, x.InputMetricCode, x.OutputMetricCode, x.ComputedAtUtc });
            e.HasIndex(x => new { x.ProductId, x.InputMetricCode, x.OutputMetricCode, x.NotEnoughHistoricalData });
            e.HasIndex(x => new { x.ProductId, x.StageCode, x.SupportsRecommendation, x.UsedByLlama });
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AINumericRecommendationCandidate>(e =>
        {
            e.ToTable("AI_NumericRecommendationCandidates");
            e.Property(x => x.HistoricalBasisJson).HasColumnType("jsonb");
            e.Property(x => x.RiskJson).HasColumnType("jsonb");
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.CohortId, x.ParameterCode, x.RecommendationVersion });
            e.HasIndex(x => new { x.ProductId, x.Status, x.CreatedAtModelUtc });
            e.HasIndex(x => new { x.AdvisoryOnly, x.HumanApprovalRequired, x.Status });
            e.HasIndex(x => x.LlamaReasoningTraceId);
            e.HasIndex(x => new { x.OperatorSummarySource, x.LlmGeneratedTextApprovedForEvidence });
            e.HasIndex(x => new { x.EvidenceGovernanceStatus, x.EvidenceQualityScore });
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SensitivityModel).WithMany().HasForeignKey(x => x.SensitivityModelId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AIRecommendationSimulationResult>(e =>
        {
            e.ToTable("AI_RecommendationSimulationResults");
            e.Property(x => x.SimulationJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RecommendationCandidateId, x.CreatedAtUtc });
            e.HasOne(x => x.RecommendationCandidate).WithMany().HasForeignKey(x => x.RecommendationCandidateId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Cascade);
        });



        modelBuilder.Entity<AILlamaReasoningTrace>(e =>
        {
            e.ToTable("AI_LlamaReasoningTraces");
            e.Property(x => x.EvidencePacketJson).HasColumnType("jsonb");
            e.Property(x => x.PromptJson).HasColumnType("jsonb");
            e.Property(x => x.RawResponseJson).HasColumnType("jsonb");
            e.Property(x => x.ParsedResponseJson).HasColumnType("jsonb");
            e.Property(x => x.MissingEvidenceJson).HasColumnType("jsonb");
            e.Property(x => x.SchemaValidationErrorsJson).HasColumnType("jsonb");
            e.Property(x => x.EvidenceSourceBreakdownJson).HasColumnType("jsonb");
            e.Property(x => x.EvidenceGovernanceWarningsJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.CohortId, x.ReasonedAtUtc });
            e.HasIndex(x => new { x.RecommendationCandidateId, x.ReasonedAtUtc });
            e.HasIndex(x => new { x.ValidationStatus, x.SafetyStatus, x.ReasonedAtUtc });
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RecommendationCandidate).WithMany().HasForeignKey(x => x.RecommendationCandidateId).OnDelete(DeleteBehavior.SetNull);
        });


        modelBuilder.Entity<AIEvidenceGovernanceAssessment>(e =>
        {
            e.ToTable("AI_EvidenceGovernanceAssessments");
            e.Property(x => x.SourceBreakdownJson).HasColumnType("jsonb");
            e.Property(x => x.WarningsJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.CohortId, x.AssessedAtUtc });
            e.HasIndex(x => new { x.RecommendationCandidateId, x.AssessedAtUtc });
            e.HasIndex(x => new { x.Status, x.EvidenceQualityScore, x.PoisoningRiskScore });
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RecommendationCandidate).WithMany().HasForeignKey(x => x.RecommendationCandidateId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.LlamaReasoningTrace).WithMany().HasForeignKey(x => x.LlamaReasoningTraceId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AIRecommendationOutcomeVerification>(e =>
        {
            e.ToTable("AI_RecommendationOutcomeVerification");
            e.Property(x => x.ExpectedMetricChangesJson).HasColumnType("jsonb");
            e.Property(x => x.ActualMetricChangesJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RecommendationCandidateId, x.SuccessStatus });
            e.HasIndex(x => new { x.VerificationStartCohortId, x.VerificationEndCohortId });
            e.HasOne(x => x.RecommendationCandidate).WithMany().HasForeignKey(x => x.RecommendationCandidateId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.VerificationStartCohort).WithMany().HasForeignKey(x => x.VerificationStartCohortId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.VerificationEndCohort).WithMany().HasForeignKey(x => x.VerificationEndCohortId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.LlamaReasoningTrace).WithMany().HasForeignKey(x => x.LlamaReasoningTraceId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AIRecommendationVerificationResult>(e =>
        {
            e.ToTable("AI_RecommendationVerificationResults");
            e.Property(x => x.VerificationJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RecommendationCandidateId, x.VerificationStartedAtUtc });
            e.HasIndex(x => new { x.VerificationStatus, x.VerificationCompletedAtUtc });
            e.HasOne(x => x.RecommendationCandidate).WithMany().HasForeignKey(x => x.RecommendationCandidateId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.BaselineCohort).WithMany().HasForeignKey(x => x.BaselineCohortId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}

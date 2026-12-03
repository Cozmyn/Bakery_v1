using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) {}

    public DbSet<User> Users => Set<User>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<DowntimeReason> DowntimeReasons => Set<DowntimeReason>();
    public DbSet<ShiftCalendar> ShiftCalendars => Set<ShiftCalendar>();

    public DbSet<DefectTypeDef> DefectTypes => Set<DefectTypeDef>();

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Ingredient> Ingredients => Set<Ingredient>();
    public DbSet<ProductRecipe> ProductRecipes => Set<ProductRecipe>();
    public DbSet<RecipeIngredient> RecipeIngredients => Set<RecipeIngredient>();
    public DbSet<ProductTolerance> ProductTolerances => Set<ProductTolerance>();
    public DbSet<ProductSegment> ProductSegments => Set<ProductSegment>();
    public DbSet<ProductDensityDefaults> ProductDensityDefaults => Set<ProductDensityDefaults>();
    public DbSet<ProductProcessLimits> ProductProcessLimits => Set<ProductProcessLimits>();

    public DbSet<Run> Runs => Set<Run>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<BatchRecipeIngredient> BatchRecipeIngredients => Set<BatchRecipeIngredient>();
    public DbSet<RunOverride> RunOverrides => Set<RunOverride>();
    public DbSet<WeightSample> WeightSamples => Set<WeightSample>();
    public DbSet<BatchWasteEvent> BatchWasteEvents => Set<BatchWasteEvent>();

    public DbSet<MeasurementEvent> MeasurementEvents => Set<MeasurementEvent>();
    public DbSet<VisualDefectEvent> VisualDefectEvents => Set<VisualDefectEvent>();
    public DbSet<EncoderEvent> EncoderEvents => Set<EncoderEvent>();
    public DbSet<IndustrialDevice> IndustrialDevices => Set<IndustrialDevice>();
    public DbSet<EncoderDevice> EncoderDevices => Set<EncoderDevice>();
    public DbSet<CameraConfigurationSnapshot> CameraConfigurationSnapshots => Set<CameraConfigurationSnapshot>();
    public DbSet<CameraHealthEvent> CameraHealthEvents => Set<CameraHealthEvent>();
    public DbSet<PieceAcquisitionMetric> PieceAcquisitionMetrics => Set<PieceAcquisitionMetric>();
    public DbSet<RawCaptureReference> RawCaptureReferences => Set<RawCaptureReference>();
    public DbSet<LineCameraOffset> LineCameraOffsets => Set<LineCameraOffset>();
    public DbSet<RulerBeltCalibrationSnapshot> RulerBeltCalibrationSnapshots => Set<RulerBeltCalibrationSnapshot>();
    public DbSet<AcquisitionIngestDeadLetter> AcquisitionIngestDeadLetters => Set<AcquisitionIngestDeadLetter>();
    public DbSet<IndustrialAcquisitionSatEvidence> IndustrialAcquisitionSatEvidences => Set<IndustrialAcquisitionSatEvidence>();
    public DbSet<OperatorEvent> OperatorEvents => Set<OperatorEvent>();
    public DbSet<LineTelemetryEvent> LineTelemetryEvents => Set<LineTelemetryEvent>();
    public DbSet<PackagingLoadEvent> PackagingLoadEvents => Set<PackagingLoadEvent>();
    public DbSet<PackagingWeightEvent> PackagingWeightEvents => Set<PackagingWeightEvent>();

    public DbSet<AnalyticsBucket20> AnalyticsBuckets20 => Set<AnalyticsBucket20>();

    public DbSet<OperatorPrompt> OperatorPrompts => Set<OperatorPrompt>();
    public DbSet<PieceLink> PieceLinks => Set<PieceLink>();

    public DbSet<Alert> Alerts => Set<Alert>();

    public DbSet<AIRunFeatureSnapshot> AIRunFeatureSnapshots => Set<AIRunFeatureSnapshot>();
    public DbSet<AILiveWindowFeature> AILiveWindowFeatures => Set<AILiveWindowFeature>();
    public DbSet<AIProductBenchmark> AIProductBenchmarks => Set<AIProductBenchmark>();
    public DbSet<AIDeviationEvent> AIDeviationEvents => Set<AIDeviationEvent>();
    public DbSet<AIRootCauseCandidate> AIRootCauseCandidates => Set<AIRootCauseCandidate>();
    public DbSet<AIRecommendation> AIRecommendations => Set<AIRecommendation>();
    public DbSet<AIRecommendationFeedback> AIRecommendationFeedback => Set<AIRecommendationFeedback>();
    public DbSet<AIRecommendationWorkflowAudit> AIRecommendationWorkflowAudits => Set<AIRecommendationWorkflowAudit>();
    public DbSet<AIRecommendationOutcome> AIRecommendationOutcomes => Set<AIRecommendationOutcome>();
    public DbSet<AIDataQualityIssue> AIDataQualityIssues => Set<AIDataQualityIssue>();
    public DbSet<AIGovernanceSignoff> AIGovernanceSignoffs => Set<AIGovernanceSignoff>();
    public DbSet<AIValidationEvidenceRecord> AIValidationEvidenceRecords => Set<AIValidationEvidenceRecord>();
    public DbSet<AICohortFlowWindow> AICohortFlowWindows => Set<AICohortFlowWindow>();
    public DbSet<AICohortPackagingMatch> AICohortPackagingMatches => Set<AICohortPackagingMatch>();
    public DbSet<AIFineTuneRecommendation> AIFineTuneRecommendations => Set<AIFineTuneRecommendation>();
    public DbSet<AICohortFeatureVector> AICohortFeatureVectors => Set<AICohortFeatureVector>();
    public DbSet<AIProductP1P2Match> AIProductP1P2Matches => Set<AIProductP1P2Match>();
    public DbSet<AIRowPositionFeatureVector> AIRowPositionFeatureVectors => Set<AIRowPositionFeatureVector>();
    public DbSet<AIMinuteProcessFeatureVector> AIMinuteProcessFeatureVectors => Set<AIMinuteProcessFeatureVector>();
    public DbSet<AIProcessStageFeatureVector> AIProcessStageFeatureVectors => Set<AIProcessStageFeatureVector>();
    public DbSet<AIHistoricalSensitivityModel> AIHistoricalSensitivityModels => Set<AIHistoricalSensitivityModel>();
    public DbSet<AINumericRecommendationCandidate> AINumericRecommendationCandidates => Set<AINumericRecommendationCandidate>();
    public DbSet<AIRecommendationSimulationResult> AIRecommendationSimulationResults => Set<AIRecommendationSimulationResult>();
    public DbSet<AIRecommendationVerificationResult> AIRecommendationVerificationResults => Set<AIRecommendationVerificationResult>();
    public DbSet<AILlamaReasoningTrace> AILlamaReasoningTraces => Set<AILlamaReasoningTrace>();
    public DbSet<AIEvidenceGovernanceAssessment> AIEvidenceGovernanceAssessments => Set<AIEvidenceGovernanceAssessment>();
    public DbSet<AIRecommendationOutcomeVerification> AIRecommendationOutcomeVerifications => Set<AIRecommendationOutcomeVerification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);


        modelBuilder.Entity<AuditLog>()
            .HasIndex(x => x.TsUtc);

        modelBuilder.Entity<AuditLog>()
            .HasIndex(x => new { x.TsUtc, x.Id });

        modelBuilder.Entity<AuditLog>()
            .HasIndex(x => new { x.UserEmail, x.TsUtc });

        modelBuilder.Entity<AuditLog>()
            .HasIndex(x => new { x.EntityType, x.TsUtc });



        modelBuilder.Entity<AIGovernanceSignoff>()
            .HasIndex(x => new { x.ReleaseVersion, x.Role, x.IsRevoked, x.ApprovedAtUtc });

        modelBuilder.Entity<AIGovernanceSignoff>()
            .HasIndex(x => x.ApprovalHash);

        modelBuilder.Entity<AIValidationEvidenceRecord>()
            .HasIndex(x => new { x.ReleaseVersion, x.EvidenceType, x.Status });

        modelBuilder.Entity<User>()
            .HasIndex(x => x.Email)
            .IsUnique();

        modelBuilder.Entity<User>()
            .HasIndex(x => new { x.ExternalProvider, x.ExternalSubject });

        modelBuilder.Entity<Ingredient>()
            .HasIndex(x => x.Code)
            .IsUnique();

        modelBuilder.Entity<Ingredient>()
            .HasIndex(x => x.ItemNumber)
            .IsUnique();

        modelBuilder.Entity<DowntimeReason>()
            .HasIndex(x => x.SortOrder);

        modelBuilder.Entity<ShiftCalendar>()
            .HasIndex(x => x.ShiftCode)
            .IsUnique();

        modelBuilder.Entity<ShiftCalendar>()
            .HasIndex(x => new { x.IsActive, x.SortOrder });

        modelBuilder.Entity<DefectTypeDef>()
            .HasIndex(x => x.Code)
            .IsUnique();

        modelBuilder.Entity<DefectTypeDef>()
            .HasIndex(x => x.SortOrder);

        modelBuilder.Entity<ProductDensityDefaults>()
            .HasOne(x => x.Product)
            .WithOne(x => x.DensityDefaults)
            .HasForeignKey<ProductDensityDefaults>(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ProductProcessLimits>()
            .HasOne(x => x.Product)
            .WithOne(x => x.ProcessLimits)
            .HasForeignKey<ProductProcessLimits>(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ProductTolerance>()
            .HasIndex(x => new { x.ProductId, x.Point })
            .IsUnique()
            .HasDatabaseName("UX_ProductTolerances_Product_Point");

        modelBuilder.Entity<ProductSegment>()
            .HasIndex(x => new { x.ProductId, x.SegmentId })
            .IsUnique();

        modelBuilder.Entity<ProductRecipe>()
            .HasIndex(x => new { x.ProductId, x.Version });

        modelBuilder.Entity<ProductRecipe>()
            .HasOne(x => x.Product)
            .WithMany(x => x.Recipes)
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RecipeIngredient>()
            .HasIndex(x => new { x.RecipeId, x.IngredientId })
            .IsUnique();

        modelBuilder.Entity<RecipeIngredient>()
            .HasOne(x => x.Recipe)
            .WithMany(x => x.Ingredients)
            .HasForeignKey(x => x.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RecipeIngredient>()
            .HasOne(x => x.Ingredient)
            .WithMany()
            .HasForeignKey(x => x.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Run>()
            .HasIndex(x => new { x.LineId, x.Status, x.StartUtc });

        modelBuilder.Entity<Batch>()
            .HasIndex(x => new { x.RunId, x.BatchNumber })
            .IsUnique();

        modelBuilder.Entity<BatchWasteEvent>()
            .HasIndex(x => new { x.RunId, x.WasteType });

        modelBuilder.Entity<BatchWasteEvent>()
            .HasIndex(x => new { x.RunId, x.WasteType, x.TsUtc });

        modelBuilder.Entity<BatchRecipeIngredient>()
            .HasOne(x => x.Batch)
            .WithMany()
            .HasForeignKey(x => x.BatchId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BatchRecipeIngredient>()
            .HasOne(x => x.Ingredient)
            .WithMany()
            .HasForeignKey(x => x.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<BatchRecipeIngredient>()
            .HasIndex(x => new { x.BatchId, x.IngredientId });

        modelBuilder.Entity<MeasurementEvent>()
            .HasIndex(x => new { x.RunId, x.Point, x.TsUtc });

        modelBuilder.Entity<MeasurementEvent>()
            .HasIndex(x => new { x.DeviceKey, x.TsUtc });

        modelBuilder.Entity<MeasurementEvent>()
            .HasIndex(x => new { x.RunId, x.DeviceKey, x.AcquisitionSequence });

        modelBuilder.Entity<MeasurementEvent>()
            .HasIndex(x => new { x.RunId, x.DeviceKey, x.ProfileFidelityPct });

        modelBuilder.Entity<MeasurementEvent>()
            .Property(x => x.QualityFlagsJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<VisualDefectEvent>()
            .HasIndex(x => new { x.RunId, x.TsUtc });

        modelBuilder.Entity<VisualDefectEvent>()
            .HasIndex(x => new { x.RunId, x.IsDefect, x.TsUtc });

        modelBuilder.Entity<VisualDefectEvent>()
            .HasIndex(x => new { x.RunId, x.PieceSeqIndex });

        modelBuilder.Entity<VisualDefectEvent>()
            .HasIndex(x => new { x.CameraId, x.TsUtc });

        modelBuilder.Entity<VisualDefectEvent>()
            .HasIndex(x => new { x.ModelVersion, x.TsUtc });

        modelBuilder.Entity<VisualDefectEvent>()
            .HasIndex(x => new { x.DeviceKey, x.TsUtc });

        modelBuilder.Entity<VisualDefectEvent>()
            .HasIndex(x => new { x.RunId, x.DeviceKey, x.InspectionSequence });

        modelBuilder.Entity<VisualDefectEvent>()
            .Property(x => x.QualityFlagsJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<EncoderEvent>()
            .HasIndex(x => new { x.RunId, x.SegmentId, x.TsUtc });

        modelBuilder.Entity<EncoderEvent>()
            .HasIndex(x => new { x.DeviceKey, x.TsUtc });

        modelBuilder.Entity<EncoderEvent>()
            .HasIndex(x => new { x.EncoderId, x.Sequence });

        modelBuilder.Entity<IndustrialDevice>()
            .HasIndex(x => x.DeviceKey)
            .IsUnique();

        modelBuilder.Entity<IndustrialDevice>()
            .HasIndex(x => new { x.HealthState, x.LastSeenUtc });

        modelBuilder.Entity<EncoderDevice>()
            .HasIndex(x => x.EncoderKey)
            .IsUnique();

        modelBuilder.Entity<EncoderDevice>()
            .HasIndex(x => x.DeviceKey);

        modelBuilder.Entity<CameraConfigurationSnapshot>()
            .HasIndex(x => new { x.DeviceKey, x.ConfigHash })
            .IsUnique();

        modelBuilder.Entity<CameraConfigurationSnapshot>()
            .Property(x => x.RoiJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<CameraConfigurationSnapshot>()
            .Property(x => x.RawGenicamJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<CameraHealthEvent>()
            .HasIndex(x => new { x.DeviceKey, x.TsUtc });

        modelBuilder.Entity<CameraHealthEvent>()
            .Property(x => x.QualityFlagsJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<PieceAcquisitionMetric>()
            .HasIndex(x => new { x.RunId, x.PieceUid, x.DeviceKey })
            .IsUnique();

        modelBuilder.Entity<PieceAcquisitionMetric>()
            .HasIndex(x => new { x.RunId, x.PieceSeqIndex });

        modelBuilder.Entity<PieceAcquisitionMetric>()
            .HasIndex(x => new { x.DeviceKey, x.TsUtc });

        modelBuilder.Entity<PieceAcquisitionMetric>()
            .HasIndex(x => new { x.RunId, x.DeviceKey, x.ProfileFidelityPct });

        modelBuilder.Entity<PieceAcquisitionMetric>()
            .Property(x => x.QualityFlagsJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<RawCaptureReference>()
            .HasIndex(x => new { x.RunId, x.PieceUid, x.DeviceKey });

        modelBuilder.Entity<RawCaptureReference>()
            .HasIndex(x => x.ExpiresAtUtc);

        modelBuilder.Entity<RawCaptureReference>()
            .Property(x => x.MetadataJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<LineCameraOffset>()
            .HasIndex(x => new { x.FromDeviceKey, x.ToDeviceKey, x.EncoderDomain })
            .IsUnique();

        modelBuilder.Entity<RulerBeltCalibrationSnapshot>()
            .HasIndex(x => new { x.DeviceKey, x.CalibrationVersion })
            .IsUnique();

        modelBuilder.Entity<RulerBeltCalibrationSnapshot>()
            .HasIndex(x => new { x.DeviceKey, x.IsActive, x.CapturedAtUtc });

        modelBuilder.Entity<RulerBeltCalibrationSnapshot>()
            .Property(x => x.ThresholdsJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<RulerBeltCalibrationSnapshot>()
            .Property(x => x.QualityFlagsJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<AcquisitionIngestDeadLetter>()
            .HasIndex(x => new { x.Status, x.TsUtc });

        modelBuilder.Entity<AcquisitionIngestDeadLetter>()
            .HasIndex(x => new { x.EdgeNodeId, x.BatchId });

        modelBuilder.Entity<AcquisitionIngestDeadLetter>()
            .Property(x => x.PayloadPreviewJson)
            .HasColumnType("jsonb");

        modelBuilder.Entity<IndustrialAcquisitionSatEvidence>()
            .HasIndex(x => new { x.RunId, x.EvidenceType, x.Status });

        modelBuilder.Entity<IndustrialAcquisitionSatEvidence>()
            .HasIndex(x => new { x.DeviceKey, x.EvidenceType, x.StartedAtUtc });

        modelBuilder.Entity<IndustrialAcquisitionSatEvidence>()
            .HasIndex(x => x.BlockerKey);

        modelBuilder.Entity<MeasurementEvent>()
            .HasIndex(x => new { x.RunId, x.DeviceKey, x.AcquisitionSequence })
            .IsUnique();

        modelBuilder.Entity<VisualDefectEvent>()
            .HasIndex(x => new { x.RunId, x.DeviceKey, x.InspectionSequence })
            .IsUnique();

        modelBuilder.Entity<EncoderEvent>()
            .HasIndex(x => new { x.RunId, x.EncoderId, x.Sequence })
            .IsUnique();

        modelBuilder.Entity<RawCaptureReference>()
            .HasIndex(x => new { x.RunId, x.PieceUid, x.DeviceKey, x.ObjectKey })
            .IsUnique();

        modelBuilder.Entity<CameraHealthEvent>()
            .HasIndex(x => new { x.DeviceKey, x.TsUtc })
            .IsUnique();

        modelBuilder.Entity<OperatorEvent>()
            .HasIndex(x => new { x.RunId, x.TsUtc });

        modelBuilder.Entity<LineTelemetryEvent>()
            .HasIndex(x => new { x.RunId, x.TsUtc });

        modelBuilder.Entity<LineTelemetryEvent>()
            .HasOne(x => x.Run)
            .WithMany()
            .HasForeignKey(x => x.RunId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<PackagingLoadEvent>()
            .HasIndex(x => new { x.RunId, x.TsUtc });

        modelBuilder.Entity<PackagingLoadEvent>()
            .HasOne(x => x.Run)
            .WithMany()
            .HasForeignKey(x => x.RunId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<PackagingWeightEvent>()
            .HasIndex(x => new { x.RunId, x.TsUtc });

        modelBuilder.Entity<PackagingWeightEvent>()
            .HasOne(x => x.Run)
            .WithMany()
            .HasForeignKey(x => x.RunId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<AnalyticsBucket20>()
            .HasIndex(x => new { x.RunId, x.BucketStartUtc })
            .IsUnique();

        modelBuilder.Entity<AnalyticsBucket20>()
            .Property(x => x.P1Json)
            .HasColumnType("jsonb");
        modelBuilder.Entity<AnalyticsBucket20>()
            .Property(x => x.P2Json)
            .HasColumnType("jsonb");
        modelBuilder.Entity<AnalyticsBucket20>()
            .Property(x => x.VisParetoJson)
            .HasColumnType("jsonb");
        modelBuilder.Entity<AnalyticsBucket20>()
            .Property(x => x.P3Json)
            .HasColumnType("jsonb");

        modelBuilder.Entity<OperatorPrompt>()
            .HasIndex(x => new { x.RunId, x.Type, x.Status });

        modelBuilder.Entity<OperatorPrompt>()
            .HasOne(x => x.Run)
            .WithMany()
            .HasForeignKey(x => x.RunId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<PieceLink>()
            .HasIndex(x => new { x.RunId, x.FromPieceUid, x.ToPieceUid })
            .IsUnique();

        modelBuilder.Entity<Alert>()
            .HasIndex(x => new { x.RunId, x.Type, x.Status });

        modelBuilder.Entity<Alert>()
            .HasIndex(x => x.DedupeKey);

        modelBuilder.Entity<RunOverride>()
            .HasOne(x => x.Run)
            .WithOne(x => x.Override)
            .HasForeignKey<RunOverride>(x => x.RunId)
            .OnDelete(DeleteBehavior.Cascade);


        modelBuilder.ConfigureAIAdvisorModels();

        // IMPORTANT: We intentionally keep raw events long-term.
    }
}

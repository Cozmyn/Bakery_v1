SELECT
  c."P1EndUtc",
  c."DominantProblemCode",
  c."DataQualityStatus",
  c."RecommendationAllowed",
  c."P1Count",
  c."ProducedProductsPerHour",
  c."ProductsPerBox",
  c."SelectedBoxCount",
  c."UnderweightBoxCount",
  c."ManualSortLossPct",
  c."VISDefectRatePct",
  cand."Status" AS candidate_status,
  cand."ParameterCode",
  cand."ProposedAdjustment",
  cand."HistoricalSampleSize",
  cand."Confidence"
FROM "AI_CohortFeatureVectors" c
LEFT JOIN "AI_NumericRecommendationCandidates" cand ON cand."CohortId" = c."CohortId"
WHERE c."Source" = 'demo-ai-learning-evidence'
ORDER BY c."P1EndUtc" DESC
LIMIT 5;


-- This mirrors the app's default learning-cohort preference when the UI has no explicit cohort selected.
SELECT
  'preferred_default_learning_cohort' AS check_name,
  c."CohortId",
  c."P1EndUtc",
  c."Source",
  c."ActionReadinessStatus",
  c."RecommendationAllowed",
  c."DominantProblemCode",
  cand."Status" AS candidate_status,
  cand."ParameterCode",
  cand."HistoricalSampleSize",
  cand."Confidence",
  cand."BlockedReason"
FROM "AI_CohortFeatureVectors" c
LEFT JOIN "AI_NumericRecommendationCandidates" cand ON cand."CohortId" = c."CohortId"
ORDER BY
  (c."Source" = 'demo-ai-learning-evidence'
   AND c."RecommendationAllowed" = TRUE
   AND c."ActionReadinessStatus" = 'EvidenceReadyForHumanReviewedNumericRecommendation') DESC,
  c."RecommendationAllowed" DESC,
  c."P1EndUtc" DESC
LIMIT 3;

-- Manual rollback only. This deletes AI cohort advisory records and never touches production event data.
DROP TABLE IF EXISTS "AI_FineTuneRecommendations";
DROP TABLE IF EXISTS "AI_CohortPackagingMatches";
DROP TABLE IF EXISTS "AI_CohortFlowWindows";

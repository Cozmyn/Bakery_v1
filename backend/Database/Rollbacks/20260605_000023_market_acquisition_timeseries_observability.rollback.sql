-- Rollback for 20260605_000023_market_acquisition_timeseries_observability.sql
DROP MATERIALIZED VIEW IF EXISTS "IndustrialAcquisitionFidelityMinute";
DROP TRIGGER IF EXISTS "TRG_CameraHealthEvents_ToFacts" ON "CameraHealthEvents";
DROP TRIGGER IF EXISTS "TRG_PieceAcquisitionMetrics_ToFacts" ON "PieceAcquisitionMetrics";
DROP FUNCTION IF EXISTS __bakery_camera_health_fact_upsert();
DROP FUNCTION IF EXISTS __bakery_piece_metric_fact_upsert();
DROP TABLE IF EXISTS "IndustrialCameraHealthFacts" CASCADE;
DROP TABLE IF EXISTS "IndustrialPieceAcquisitionMetricFacts" CASCADE;

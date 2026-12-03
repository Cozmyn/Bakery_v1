-- 20260514_000001_baseline_schema.sql
-- Baseline schema for Bakery AI Advisor. Idempotent for fresh databases and safe for legacy databases.
-- This replaces startup EnsureCreatedAsync + inline raw SQL with a versioned migration file.

-- Runs on first DB initialization (fresh volume)
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";


-- Core schema (fresh DB). Designed for PostgreSQL 16.
-- IMPORTANT: We create the heavy event tables as PARTITIONED by TsUtc (calendar-quarter partitions are created in 020_*).

-- USERS
CREATE TABLE IF NOT EXISTS "Users" (
  "Id" uuid PRIMARY KEY,
  "Email" varchar(200) NOT NULL,
  "PasswordHash" text NOT NULL,
  "Role" integer NOT NULL,
  "IsActive" boolean NOT NULL DEFAULT true,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_Users_Email" ON "Users" ("Email");


-- AUDIT LOGS (compliance, immutable)
CREATE TABLE IF NOT EXISTS "AuditLogs" (
  "Id" uuid PRIMARY KEY,
  "TsUtc" timestamptz NOT NULL,
  "Method" varchar(16) NOT NULL,
  "Path" varchar(300) NOT NULL,
  "Action" varchar(600) NOT NULL,
  "UserEmail" varchar(200) NULL,
  "UserRole" varchar(30) NULL,
  "EntityType" varchar(80) NULL,
  "EntityId" varchar(80) NULL,
  "IpAddress" varchar(64) NULL,
  "StatusCode" integer NOT NULL,
  "DetailJson" text NULL
);
CREATE INDEX IF NOT EXISTS "IX_AuditLogs_TsUtc" ON "AuditLogs" ("TsUtc");
CREATE INDEX IF NOT EXISTS "IX_AuditLogs_TsUtc_Id" ON "AuditLogs" ("TsUtc", "Id");
CREATE INDEX IF NOT EXISTS "IX_AuditLogs_UserEmail_TsUtc" ON "AuditLogs" ("UserEmail","TsUtc");
CREATE INDEX IF NOT EXISTS "IX_AuditLogs_EntityType_TsUtc" ON "AuditLogs" ("EntityType","TsUtc");

-- MASTER: DOWNTIME REASONS
CREATE TABLE IF NOT EXISTS "DowntimeReasons" (
  "Id" uuid PRIMARY KEY,
  "Code" varchar(40) NOT NULL,
  "Label" varchar(120) NOT NULL,
  "Category" varchar(60) NOT NULL,
  "IsOneTap" boolean NOT NULL DEFAULT true,
  "SortOrder" integer NOT NULL DEFAULT 100,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_DowntimeReasons_Code" ON "DowntimeReasons" ("Code");
CREATE INDEX IF NOT EXISTS "IX_DowntimeReasons_SortOrder" ON "DowntimeReasons" ("SortOrder");

-- MASTER: SHIFT CALENDAR
CREATE TABLE IF NOT EXISTS "ShiftCalendars" (
  "Id" uuid PRIMARY KEY,
  "ShiftCode" varchar(20) NOT NULL,
  "ShiftName" varchar(80) NOT NULL,
  "StartHour" integer NOT NULL,
  "StartMinute" integer NOT NULL,
  "DurationMinutes" integer NOT NULL DEFAULT 480,
  "IsActive" boolean NOT NULL DEFAULT true,
  "SortOrder" integer NOT NULL DEFAULT 100,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_ShiftCalendars_ShiftCode" ON "ShiftCalendars" ("ShiftCode");
CREATE INDEX IF NOT EXISTS "IX_ShiftCalendars_IsActive_SortOrder" ON "ShiftCalendars" ("IsActive", "SortOrder");

-- MASTER: DEFECT TYPES
CREATE TABLE IF NOT EXISTS "DefectTypes" (
  "Id" uuid PRIMARY KEY,
  "Code" varchar(40) NOT NULL,
  "Label" varchar(120) NOT NULL,
  "Category" varchar(40) NOT NULL,
  "SortOrder" integer NOT NULL DEFAULT 100,
  "IsActive" boolean NOT NULL DEFAULT true,
  "SeverityDefault" integer NOT NULL DEFAULT 2,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_DefectTypes_Code" ON "DefectTypes" ("Code");
CREATE INDEX IF NOT EXISTS "IX_DefectTypes_SortOrder" ON "DefectTypes" ("SortOrder");

-- MASTER: INGREDIENTS
CREATE TABLE IF NOT EXISTS "Ingredients" (
  "Id" uuid PRIMARY KEY,
  "ItemNumber" integer NOT NULL,
  "Code" varchar(40) NOT NULL,
  "Name" varchar(200) NOT NULL,
  "DefaultUnit" varchar(16) NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_Ingredients_Code" ON "Ingredients" ("Code");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_Ingredients_ItemNumber" ON "Ingredients" ("ItemNumber");

-- MASTER: PRODUCTS
CREATE TABLE IF NOT EXISTS "Products" (
  "Id" uuid PRIMARY KEY,
  "Code" varchar(50) NOT NULL,
  "Name" varchar(200) NOT NULL,
  "IsActive" boolean NOT NULL DEFAULT true,
  "PublishedAtUtc" timestamptz NULL,
  "CostPerUnit" numeric NULL,
  "ValuePerUnit" numeric NULL,
  "CostPerHour" numeric NULL,
  "IdealCycleTimeSec" integer NULL,
  "TargetSpeedDefaultMps" numeric NULL,
  "ProofingMinMinutes" integer NULL,
  "ProofingMaxMinutes" integer NULL,
  "NominalUnitWeightG_P3" numeric NULL,
  "VisToP3Minutes" integer NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_Products_Code" ON "Products" ("Code");

-- PRODUCTS: DENSITY DEFAULTS (1:1)
CREATE TABLE IF NOT EXISTS "ProductDensityDefaults" (
  "ProductId" uuid PRIMARY KEY,
  "DensityP1_GPerCm3" numeric NOT NULL,
  "DensityP2_GPerCm3" numeric NOT NULL,
  "DensityP3_GPerCm3" numeric NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_ProductDensityDefaults_Products" FOREIGN KEY ("ProductId") REFERENCES "Products"("Id") ON DELETE CASCADE
);



-- PRODUCTS: PROCESS & PACKAGING LIMITS (1:1)
CREATE TABLE IF NOT EXISTS "ProductProcessLimits" (
  "ProductId" uuid PRIMARY KEY,
  "ProoferTemperatureTargetC" numeric NULL,
  "ProoferTemperatureMinC" numeric NULL,
  "ProoferTemperatureMaxC" numeric NULL,
  "ProoferTimeTargetMinutes" numeric NULL,
  "ProoferTimeMinMinutes" numeric NULL,
  "ProoferTimeMaxMinutes" numeric NULL,
  "LineSpeedTargetMps" numeric NULL,
  "LineSpeedMinMps" numeric NULL,
  "LineSpeedMaxMps" numeric NULL,
  "ProductsPerHourTarget" numeric NULL,
  "ProductsPerHourMin" numeric NULL,
  "ProductsPerHourMax" numeric NULL,
  "OvenZone1TemperatureTargetC" numeric NULL,
  "OvenZone1TemperatureMinC" numeric NULL,
  "OvenZone1TemperatureMaxC" numeric NULL,
  "OvenZone2TemperatureTargetC" numeric NULL,
  "OvenZone2TemperatureMinC" numeric NULL,
  "OvenZone2TemperatureMaxC" numeric NULL,
  "OvenZone3TemperatureTargetC" numeric NULL,
  "OvenZone3TemperatureMinC" numeric NULL,
  "OvenZone3TemperatureMaxC" numeric NULL,
  "OvenZone4TemperatureTargetC" numeric NULL,
  "OvenZone4TemperatureMinC" numeric NULL,
  "OvenZone4TemperatureMaxC" numeric NULL,
  "CoolerTemperatureTargetC" numeric NULL,
  "CoolerTemperatureMinC" numeric NULL,
  "CoolerTemperatureMaxC" numeric NULL,
  "FreezerTemperatureTargetC" numeric NULL,
  "FreezerTemperatureMinC" numeric NULL,
  "FreezerTemperatureMaxC" numeric NULL,
  "PackProductsPerBoxTarget" numeric NULL,
  "PackProductsPerBoxMin" numeric NULL,
  "PackProductsPerBoxMax" numeric NULL,
  "PackAverageWeightTargetG" numeric NULL,
  "PackAverageWeightMinG" numeric NULL,
  "PackAverageWeightMaxG" numeric NULL,
  "VisTtlOverrideSeconds" integer NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_ProductProcessLimits_Products" FOREIGN KEY ("ProductId") REFERENCES "Products"("Id") ON DELETE CASCADE
);

-- PRODUCTS: TOLERANCES
CREATE TABLE IF NOT EXISTS "ProductTolerances" (
  "Id" uuid PRIMARY KEY,
  "ProductId" uuid NOT NULL,
  "Point" integer NOT NULL,
  "WidthMinMm" numeric NULL,
  "WidthMaxMm" numeric NULL,
  "LengthMinMm" numeric NULL,
  "LengthMaxMm" numeric NULL,
  "HeightMinMm" numeric NULL,
  "HeightMaxMm" numeric NULL,
  "VolumeMinMm3" numeric NULL,
  "VolumeMaxMm3" numeric NULL,
  "WeightMinG" numeric NULL,
  "WeightMaxG" numeric NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_ProductTolerances_Products" FOREIGN KEY ("ProductId") REFERENCES "Products"("Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_ProductTolerances_Product_Point" ON "ProductTolerances" ("ProductId", "Point");

-- PRODUCTS: SEGMENTS
CREATE TABLE IF NOT EXISTS "ProductSegments" (
  "Id" uuid PRIMARY KEY,
  "ProductId" uuid NOT NULL,
  "SegmentId" integer NOT NULL,
  "LengthM" numeric NOT NULL,
  "TargetSpeedMps" numeric NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_ProductSegments_Products" FOREIGN KEY ("ProductId") REFERENCES "Products"("Id") ON DELETE CASCADE
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_ProductSegments_Product_Segment" ON "ProductSegments" ("ProductId", "SegmentId");

-- PRODUCTS: RECIPES (versioned)
CREATE TABLE IF NOT EXISTS "ProductRecipes" (
  "Id" uuid PRIMARY KEY,
  "ProductId" uuid NOT NULL,
  "Version" integer NOT NULL DEFAULT 1,
  "IsCurrent" boolean NOT NULL DEFAULT true,
  "ProductsPerBatch" integer NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_ProductRecipes_Products" FOREIGN KEY ("ProductId") REFERENCES "Products"("Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_ProductRecipes_Product_Version" ON "ProductRecipes" ("ProductId", "Version");

-- RECIPES: INGREDIENT LINES
CREATE TABLE IF NOT EXISTS "RecipeIngredients" (
  "Id" uuid PRIMARY KEY,
  "RecipeId" uuid NOT NULL,
  "IngredientId" uuid NOT NULL,
  "Quantity" numeric NOT NULL,
  "Unit" varchar(16) NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_RecipeIngredients_Recipes" FOREIGN KEY ("RecipeId") REFERENCES "ProductRecipes"("Id") ON DELETE CASCADE,
  CONSTRAINT "FK_RecipeIngredients_Ingredients" FOREIGN KEY ("IngredientId") REFERENCES "Ingredients"("Id") ON DELETE RESTRICT
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_RecipeIngredients_Recipe_Ingredient" ON "RecipeIngredients" ("RecipeId", "IngredientId");

-- RUNS
CREATE TABLE IF NOT EXISTS "Runs" (
  "Id" uuid PRIMARY KEY,
  "ProductId" uuid NOT NULL,
  "StartUtc" timestamptz NOT NULL,
  "ProductionEndUtc" timestamptz NULL,
  "EndUtc" timestamptz NULL,
  "Status" integer NOT NULL,
  "WipWindowSec" integer NOT NULL DEFAULT 900,
  "GreyZoneStartUtc" timestamptz NULL,
  "GreyZoneEndUtc" timestamptz NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_Runs_Products" FOREIGN KEY ("ProductId") REFERENCES "Products"("Id") ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS "IX_Runs_ProductId" ON "Runs" ("ProductId");
CREATE INDEX IF NOT EXISTS "IX_Runs_StartUtc" ON "Runs" ("StartUtc");

-- BATCHES
CREATE TABLE IF NOT EXISTS "Batches" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL,
  "BatchNumber" integer NOT NULL,
  "MixedAtUtc" timestamptz NULL,
  "AddedToLineAtUtc" timestamptz NULL,
  "Status" integer NOT NULL,
  "Disposition" integer NOT NULL,
  "DiscardedAtUtc" timestamptz NULL,
  "DiscardAmountKg" numeric NULL,
  "DiscardReasonCode" text NULL,
  "DiscardComment" text NULL,
  "ProofingActualMinutes" integer NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_Batches_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_Batches_Run_BatchNumber" ON "Batches" ("RunId", "BatchNumber");

-- BATCH MIX SHEET (operator editable)
CREATE TABLE IF NOT EXISTS "BatchRecipeIngredients" (
  "Id" uuid PRIMARY KEY,
  "BatchId" uuid NOT NULL,
  "IngredientId" uuid NOT NULL,
  "Quantity" numeric NOT NULL,
  "Unit" varchar(16) NOT NULL,
  "IsAdded" boolean NOT NULL DEFAULT false,
  "IsRemoved" boolean NOT NULL DEFAULT false,
  "ReasonCode" text NULL,
  "Comment" text NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_BatchRecipeIngredients_Batches" FOREIGN KEY ("BatchId") REFERENCES "Batches"("Id") ON DELETE CASCADE,
  CONSTRAINT "FK_BatchRecipeIngredients_Ingredients" FOREIGN KEY ("IngredientId") REFERENCES "Ingredients"("Id") ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS "IX_BatchRecipeIngredients_Batch_Ingredient" ON "BatchRecipeIngredients" ("BatchId", "IngredientId");

-- RUN OVERRIDES (densities)
CREATE TABLE IF NOT EXISTS "RunOverrides" (
  "RunId" uuid PRIMARY KEY,
  "DensityP1_GPerCm3" numeric NULL,
  "DensityP2_GPerCm3" numeric NULL,
  "DensityP3_GPerCm3" numeric NULL,
  "ReasonCode" text NULL,
  "Comment" text NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_RunOverrides_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE
);

-- WEIGHT SAMPLES
CREATE TABLE IF NOT EXISTS "WeightSamples" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL,
  "Point" integer NOT NULL,
  "SampledAtUtc" timestamptz NOT NULL,
  "PiecesCount" integer NOT NULL,
  "WeightsGJson" text NOT NULL,
  "ComputedKFactor" numeric NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_WeightSamples_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_WeightSamples_Run_Point" ON "WeightSamples" ("RunId", "Point");

-- BATCH WASTE EVENTS (mix scrap etc.)
CREATE TABLE IF NOT EXISTS "BatchWasteEvents" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL,
  "BatchId" uuid NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "WasteType" varchar(50) NOT NULL,
  "AmountKg" numeric NOT NULL,
  "EquivalentUnits" numeric NOT NULL,
  "ValueLoss" numeric NOT NULL,
  "ReasonCode" text NULL,
  "Comment" text NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_BatchWasteEvents_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE,
  CONSTRAINT "FK_BatchWasteEvents_Batches" FOREIGN KEY ("BatchId") REFERENCES "Batches"("Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_BatchWasteEvents_Run_Ts" ON "BatchWasteEvents" ("RunId", "TsUtc");
CREATE INDEX IF NOT EXISTS "IX_BatchWasteEvents_Run_WasteType" ON "BatchWasteEvents" ("RunId", "WasteType");
CREATE INDEX IF NOT EXISTS "IX_BatchWasteEvents_Run_WasteType_Ts" ON "BatchWasteEvents" ("RunId", "WasteType", "TsUtc");

-- OPERATOR PROMPTS
CREATE TABLE IF NOT EXISTS "OperatorPrompts" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL,
  "Type" varchar(60) NOT NULL,
  "Status" integer NOT NULL,
  "TriggeredAtUtc" timestamptz NOT NULL,
  "ThresholdSec" integer NOT NULL DEFAULT 60,
  "PayloadJson" text NOT NULL DEFAULT '{}',
  "ResolvedAtUtc" timestamptz NULL,
  "ResolvedBy" text NULL,
  "ResolutionCode" text NULL,
  "ReasonCode" text NULL,
  "Comment" text NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_OperatorPrompts_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_OperatorPrompts_Run_Type_Status" ON "OperatorPrompts" ("RunId", "Type", "Status");

-- PIECE LINKS
CREATE TABLE IF NOT EXISTS "PieceLinks" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL,
  "FromPoint" varchar(8) NOT NULL,
  "ToPoint" varchar(8) NOT NULL,
  "FromPieceUid" varchar(120) NOT NULL,
  "ToPieceUid" varchar(120) NOT NULL,
  "Confidence" numeric NOT NULL,
  "LinkedAtUtc" timestamptz NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_PieceLinks_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_PieceLinks_Run_From_To" ON "PieceLinks" ("RunId", "FromPieceUid", "ToPieceUid");

-- ALERTS (persistent)
CREATE TABLE IF NOT EXISTS "Alerts" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NULL,
  "Type" varchar(60) NOT NULL,
  "Title" varchar(120) NOT NULL,
  "Message" varchar(600) NOT NULL,
  "Severity" integer NOT NULL,
  "Status" integer NOT NULL,
  "TriggeredAtUtc" timestamptz NOT NULL,
  "SnoozedUntilUtc" timestamptz NULL,
  "AcknowledgedByEmail" varchar(200) NULL,
  "AcknowledgedAtUtc" timestamptz NULL,
  "ClosedAtUtc" timestamptz NULL,
  "DedupeKey" varchar(160) NULL,
  "MetadataJson" text NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_Alerts_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS "IX_Alerts_RunId_Type_Status" ON "Alerts" ("RunId", "Type", "Status");
CREATE INDEX IF NOT EXISTS "IX_Alerts_DedupeKey" ON "Alerts" ("DedupeKey");

-- =====================
-- EVENT TABLES (PARTITIONED BY TsUtc)
-- NOTE: We do NOT create PK/UNIQUE constraints on Id alone because Postgres requires partition key to be part of a UNIQUE constraint.
-- Id is a UUID, so collisions are practically impossible.

CREATE TABLE IF NOT EXISTS "MeasurementEvents" (
  "Id" uuid NOT NULL,
  "RunId" uuid NOT NULL,
  "Point" integer NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "CohortId" varchar(32) NULL,
  "RowIndex" integer NULL,
  "PosInRow" integer NULL,
  "PieceSeqIndex" integer NOT NULL,
  "WidthMm" numeric NOT NULL,
  "LengthMm" numeric NOT NULL,
  "HeightMm" numeric NOT NULL,
  "VolumeMm3" numeric NOT NULL,
  "EstimatedWeightG" numeric NOT NULL,
  "WeightConfidence" integer NOT NULL,
  "SourceDeviceId" varchar(50) NOT NULL,
  "PieceUid" varchar(120) NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
) PARTITION BY RANGE ("TsUtc");

CREATE TABLE IF NOT EXISTS "VisualDefectEvents" (
  "Id" uuid NOT NULL,
  "RunId" uuid NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "IsDefect" boolean NOT NULL,
  "DefectType" varchar(80) NOT NULL,
  "Confidence" numeric NOT NULL,
  "ImageTokenId" text NULL,
  "CohortHintId" text NULL,
  "CameraId" varchar(80) NULL,
  "ModelVersion" varchar(120) NULL,
  "LightingProfile" varchar(80) NULL,
  "ReviewStatus" varchar(40) NOT NULL DEFAULT 'UNREVIEWED',
  "HumanCorrectedLabel" varchar(80) NULL,
  "PieceSeqIndex" integer NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
) PARTITION BY RANGE ("TsUtc");

CREATE TABLE IF NOT EXISTS "EncoderEvents" (
  "Id" uuid NOT NULL,
  "RunId" uuid NOT NULL,
  "SegmentId" integer NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "SpeedMps" numeric NOT NULL,
  "IsStopped" boolean NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
) PARTITION BY RANGE ("TsUtc");

CREATE TABLE IF NOT EXISTS "OperatorEvents" (
  "Id" uuid NOT NULL,
  "RunId" uuid NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "Type" varchar(60) NOT NULL,
  "ReasonCode" varchar(60) NULL,
  "Comment" text NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
) PARTITION BY RANGE ("TsUtc");



-- LIVE PROCESS TELEMETRY
CREATE TABLE IF NOT EXISTS "LineTelemetryEvents" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "ProoferTemperatureC" numeric NULL,
  "ProoferTimeMinutes" numeric NULL,
  "LineSpeedMps" numeric NULL,
  "ProductsPerHour" numeric NULL,
  "OvenZone1TemperatureC" numeric NULL,
  "OvenZone2TemperatureC" numeric NULL,
  "OvenZone3TemperatureC" numeric NULL,
  "OvenZone4TemperatureC" numeric NULL,
  "CoolerTemperatureC" numeric NULL,
  "FreezerTemperatureC" numeric NULL,
  "SourceDeviceId" varchar(80) NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_LineTelemetryEvents_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_LineTelemetryEvents_Run_Ts" ON "LineTelemetryEvents" ("RunId", "TsUtc");

CREATE TABLE IF NOT EXISTS "PackagingLoadEvents" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "ProductsInBox" integer NOT NULL,
  "TargetProductsInBox" integer NOT NULL,
  "SourceDeviceId" varchar(80) NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_PackagingLoadEvents_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_PackagingLoadEvents_Run_Ts" ON "PackagingLoadEvents" ("RunId", "TsUtc");

CREATE TABLE IF NOT EXISTS "PackagingWeightEvents" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL,
  "TsUtc" timestamptz NOT NULL,
  "WeightG" numeric NOT NULL,
  "SourceDeviceId" varchar(80) NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL,
  CONSTRAINT "FK_PackagingWeightEvents_Runs" FOREIGN KEY ("RunId") REFERENCES "Runs"("Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_PackagingWeightEvents_Run_Ts" ON "PackagingWeightEvents" ("RunId", "TsUtc");

-- Persisted analytics rollups (20-minute buckets) for reporting
CREATE TABLE IF NOT EXISTS "AnalyticsBuckets20" (
  "Id" uuid NOT NULL,
  "RunId" uuid NOT NULL,
  "BucketStartUtc" timestamptz NOT NULL,
  "BucketEndUtc" timestamptz NOT NULL,
  "Positions" integer NOT NULL,
  "P1StartPieceSeq" integer NOT NULL,
  "P1EndPieceSeq" integer NOT NULL,
  "P1PieceCount" integer NOT NULL,
  "P2PieceCount" integer NOT NULL,
  "IsFinal" boolean NOT NULL,
  "P1Json" jsonb NOT NULL,
  "P2Json" jsonb NOT NULL,
  "VisParetoJson" jsonb NOT NULL,
  "P3Json" jsonb NOT NULL,
  "CreatedAtUtc" timestamptz NOT NULL,
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL,
  "DataStamp" text NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "UX_AnalyticsBuckets20_Run_Bucket" ON "AnalyticsBuckets20" ("RunId", "BucketStartUtc");
CREATE INDEX IF NOT EXISTS "IX_AnalyticsBuckets20_Run" ON "AnalyticsBuckets20" ("RunId");
CREATE INDEX IF NOT EXISTS "IX_AnalyticsBuckets20_Bucket" ON "AnalyticsBuckets20" ("BucketStartUtc");

-- Helpful indexes on parent (non-unique); per-partition indexes created in 030_*.
CREATE INDEX IF NOT EXISTS "IX_MeasurementEvents_Run_Point_Ts" ON "MeasurementEvents" ("RunId", "Point", "TsUtc");
CREATE INDEX IF NOT EXISTS "IX_MeasurementEvents_Ts" ON "MeasurementEvents" ("TsUtc");
CREATE INDEX IF NOT EXISTS "IX_MeasurementEvents_PieceUid" ON "MeasurementEvents" ("PieceUid");

CREATE INDEX IF NOT EXISTS "IX_VisualDefectEvents_Run_Ts" ON "VisualDefectEvents" ("RunId", "TsUtc");
CREATE INDEX IF NOT EXISTS "IX_VisualDefectEvents_Run_IsDefect_Ts" ON "VisualDefectEvents" ("RunId", "IsDefect", "TsUtc");
CREATE INDEX IF NOT EXISTS "IX_VisualDefectEvents_Defect_Ts" ON "VisualDefectEvents" ("DefectType", "TsUtc");
CREATE INDEX IF NOT EXISTS "IX_VisualDefectEvents_Run_Piece" ON "VisualDefectEvents" ("RunId", "PieceSeqIndex");

CREATE INDEX IF NOT EXISTS "IX_EncoderEvents_Run_Segment_Ts" ON "EncoderEvents" ("RunId", "SegmentId", "TsUtc");
CREATE INDEX IF NOT EXISTS "IX_EncoderEvents_Segment_Ts" ON "EncoderEvents" ("SegmentId", "TsUtc");

CREATE INDEX IF NOT EXISTS "IX_OperatorEvents_Run_Ts" ON "OperatorEvents" ("RunId", "TsUtc");
CREATE INDEX IF NOT EXISTS "IX_OperatorEvents_Type_Ts" ON "OperatorEvents" ("Type", "TsUtc");

CREATE INDEX IF NOT EXISTS "IX_VisualDefectEvents_Camera_Ts" ON "VisualDefectEvents" ("CameraId", "TsUtc");
CREATE INDEX IF NOT EXISTS "IX_VisualDefectEvents_Model_Ts" ON "VisualDefectEvents" ("ModelVersion", "TsUtc");


-- AI Advisor database foundation.
-- This file is idempotent and safe for fresh PostgreSQL initialization.
-- Runtime services are still disabled until later approved steps.

CREATE TABLE IF NOT EXISTS "AI_RunFeatureSnapshots" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "RecipeId" uuid NULL,
  "RecipeVersion" varchar(80) NULL,
  "LineId" varchar(80) NULL,
  "ShiftCode" varchar(40) NULL,
  "RunStartUtc" timestamptz NOT NULL,
  "RunEndUtc" timestamptz NULL,
  "RunDurationMinutes" numeric NULL,
  "PlannedQuantity" numeric NULL,
  "ActualQuantity" numeric NULL,
  "ActualProductsPerHour" numeric NULL,
  "OeeAvailability" numeric NULL,
  "OeePerformance" numeric NULL,
  "OeeQuality" numeric NULL,
  "OeeTotal" numeric NULL,
  "DefectRatePct" numeric NULL,
  "RejectRatePct" numeric NULL,
  "DowntimeMinutes" numeric NULL,
  "DowntimeEventsCount" integer NULL,
  "UnplannedDowntimeMinutes" numeric NULL,
  "AverageLineSpeed" numeric NULL,
  "AverageEncoderSpeed" numeric NULL,
  "SpeedStabilityScore" numeric NULL,
  "AverageP1Length" numeric NULL,
  "AverageP1Width" numeric NULL,
  "AverageP1Height" numeric NULL,
  "AverageP2Length" numeric NULL,
  "AverageP2Width" numeric NULL,
  "AverageP2Height" numeric NULL,
  "AverageP3Length" numeric NULL,
  "AverageP3Width" numeric NULL,
  "AverageP3Height" numeric NULL,
  "AverageEstimatedWeightG" numeric NULL,
  "AverageBoxWeightG" numeric NULL,
  "PackagingRejectCount" integer NULL,
  "PackagingRejectRate" numeric NULL,
  "AverageProoferTemperature" numeric NULL,
  "AverageProoferTime" numeric NULL,
  "AverageOvenZone1Temperature" numeric NULL,
  "AverageOvenZone2Temperature" numeric NULL,
  "AverageOvenZone3Temperature" numeric NULL,
  "AverageOvenZone4Temperature" numeric NULL,
  "AverageCoolerTemperature" numeric NULL,
  "AverageFreezerTemperature" numeric NULL,
  "AverageAmbientTemperature" numeric NULL,
  "AverageAmbientHumidity" numeric NULL,
  "AverageDoughTemperature" numeric NULL,
  "AverageWaterTemperature" numeric NULL,
  "DataCompletenessScore" numeric NOT NULL DEFAULT 0,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_RunFeatureSnapshots_Run" ON "AI_RunFeatureSnapshots" ("RunId");
CREATE INDEX IF NOT EXISTS "IX_AI_RunFeatureSnapshots_Product_Start" ON "AI_RunFeatureSnapshots" ("ProductId", "RunStartUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RunFeatureSnapshots_Context" ON "AI_RunFeatureSnapshots" ("ProductId", "RecipeId", "LineId", "ShiftCode");

CREATE TABLE IF NOT EXISTS "AI_LiveWindowFeatures" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "RecipeId" uuid NULL,
  "RecipeVersion" varchar(80) NULL,
  "LineId" varchar(80) NULL,
  "ShiftCode" varchar(40) NULL,
  "WindowStartUtc" timestamptz NOT NULL,
  "WindowEndUtc" timestamptz NOT NULL,
  "LineStatus" varchar(40) NULL,
  "ProductsPerHour" numeric NULL,
  "OeeAvailability" numeric NULL,
  "OeePerformance" numeric NULL,
  "OeeQuality" numeric NULL,
  "OeeTotal" numeric NULL,
  "DefectRatePct" numeric NULL,
  "RejectRatePct" numeric NULL,
  "DowntimeMinutes" numeric NULL,
  "DowntimeEventsCount" integer NULL,
  "AverageLineSpeed" numeric NULL,
  "AverageEncoderSpeed" numeric NULL,
  "SpeedStabilityScore" numeric NULL,
  "AverageP1Length" numeric NULL,
  "AverageP2Length" numeric NULL,
  "AverageP3Length" numeric NULL,
  "AverageEstimatedWeightG" numeric NULL,
  "AverageBoxWeightG" numeric NULL,
  "PackagingRejectRate" numeric NULL,
  "AverageProoferTemperature" numeric NULL,
  "AverageProoferTime" numeric NULL,
  "AverageOvenZone1Temperature" numeric NULL,
  "AverageOvenZone2Temperature" numeric NULL,
  "AverageOvenZone3Temperature" numeric NULL,
  "AverageOvenZone4Temperature" numeric NULL,
  "AverageCoolerTemperature" numeric NULL,
  "AverageFreezerTemperature" numeric NULL,
  "AverageAmbientTemperature" numeric NULL,
  "AverageAmbientHumidity" numeric NULL,
  "AverageDoughTemperature" numeric NULL,
  "AverageWaterTemperature" numeric NULL,
  "DataCompletenessScore" numeric NOT NULL DEFAULT 0,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_LiveWindowFeatures_Run_Window" ON "AI_LiveWindowFeatures" ("RunId", "WindowStartUtc", "WindowEndUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_LiveWindowFeatures_Product_Window" ON "AI_LiveWindowFeatures" ("ProductId", "WindowStartUtc");

CREATE TABLE IF NOT EXISTS "AI_ProductBenchmarks" (
  "Id" uuid PRIMARY KEY,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "RecipeId" uuid NULL,
  "RecipeVersion" varchar(80) NULL,
  "LineId" varchar(80) NULL,
  "ShiftCode" varchar(40) NULL,
  "MetricCode" varchar(80) NOT NULL,
  "SegmentId" integer NOT NULL DEFAULT 0,
  "SampleCount" integer NOT NULL DEFAULT 0,
  "Mean" numeric NULL,
  "Median" numeric NULL,
  "P10" numeric NULL,
  "P25" numeric NULL,
  "P75" numeric NULL,
  "P90" numeric NULL,
  "StdDev" numeric NULL,
  "BestRunMedian" numeric NULL,
  "DataQualityScore" numeric NOT NULL DEFAULT 0,
  "ConfidenceLevel" varchar(20) NOT NULL DEFAULT 'Low',
  "ValidFromUtc" timestamptz NOT NULL,
  "ValidToUtc" timestamptz NULL,
  "ComputedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_ProductBenchmarks_Context" ON "AI_ProductBenchmarks" ("ProductId", "RecipeId", "LineId", "ShiftCode", "MetricCode", "SegmentId", "ValidFromUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_ProductBenchmarks_Current" ON "AI_ProductBenchmarks" ("ProductId", "MetricCode", "ValidToUtc");

CREATE TABLE IF NOT EXISTS "AI_DeviationEvents" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "LiveWindowFeatureId" uuid NULL REFERENCES "AI_LiveWindowFeatures"("Id") ON DELETE SET NULL,
  "ProductBenchmarkId" uuid NULL REFERENCES "AI_ProductBenchmarks"("Id") ON DELETE SET NULL,
  "MetricCode" varchar(80) NOT NULL,
  "ActualValue" numeric NULL,
  "ExpectedValue" numeric NULL,
  "BenchmarkMedian" numeric NULL,
  "BenchmarkP25" numeric NULL,
  "BenchmarkP75" numeric NULL,
  "DeviationValue" numeric NULL,
  "DeviationPercent" numeric NULL,
  "Direction" varchar(20) NOT NULL DEFAULT 'UNKNOWN',
  "Severity" varchar(20) NOT NULL DEFAULT 'Watch',
  "Status" varchar(20) NOT NULL DEFAULT 'Open',
  "ConfidenceScore" numeric NOT NULL DEFAULT 0,
  "DetectionReason" varchar(300) NOT NULL DEFAULT '',
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "DedupeKey" varchar(240) NOT NULL DEFAULT '',
  "DetectedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "AcknowledgedAtUtc" timestamptz NULL,
  "ClosedAtUtc" timestamptz NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_DeviationEvents_Dedupe" ON "AI_DeviationEvents" ("DedupeKey");
CREATE INDEX IF NOT EXISTS "IX_AI_DeviationEvents_Run_Status_Detected" ON "AI_DeviationEvents" ("RunId", "Status", "DetectedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_DeviationEvents_Product_Metric_Detected" ON "AI_DeviationEvents" ("ProductId", "MetricCode", "DetectedAtUtc");

CREATE TABLE IF NOT EXISTS "AI_RootCauseCandidates" (
  "Id" uuid PRIMARY KEY,
  "DeviationEventId" uuid NOT NULL REFERENCES "AI_DeviationEvents"("Id") ON DELETE CASCADE,
  "Category" varchar(60) NOT NULL,
  "CauseCode" varchar(80) NOT NULL,
  "CauseTitle" varchar(240) NOT NULL,
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "ContributionScore" numeric NOT NULL DEFAULT 0,
  "ConfidenceScore" numeric NOT NULL DEFAULT 0,
  "ConfidenceLevel" varchar(20) NOT NULL DEFAULT 'Low',
  "Rank" integer NOT NULL DEFAULT 0,
  "RecommendedActionType" varchar(60) NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_RootCauseCandidates_Deviation_Rank" ON "AI_RootCauseCandidates" ("DeviationEventId", "Rank");

CREATE TABLE IF NOT EXISTS "AI_Recommendations" (
  "Id" uuid PRIMARY KEY,
  "DeviationEventId" uuid NULL REFERENCES "AI_DeviationEvents"("Id") ON DELETE SET NULL,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "Title" varchar(220) NOT NULL,
  "Summary" text NOT NULL,
  "RecommendedAction" text NOT NULL,
  "ExpectedImpact" text NULL,
  "FollowUpKpi" varchar(120) NULL,
  "ActionType" varchar(60) NOT NULL DEFAULT 'InspectOnly',
  "RiskLevel" varchar(20) NOT NULL DEFAULT 'Low',
  "ConfidenceScore" numeric NOT NULL DEFAULT 0,
  "ConfidenceLevel" varchar(20) NOT NULL DEFAULT 'Low',
  "ApprovalRequired" boolean NOT NULL DEFAULT true,
  "Status" varchar(30) NOT NULL DEFAULT 'Pending',
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "StructuredActionsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  "PracticalAdviceAvailable" boolean NOT NULL DEFAULT false,
  "FeedbackAllowed" boolean NOT NULL DEFAULT false,
  "PracticalAdviceReason" varchar(300) NULL,
  "PracticalMeasureJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "SuggestedParameter" varchar(120) NULL,
  "CurrentValue" numeric NULL,
  "TargetValue" numeric NULL,
  "MinAllowedValue" numeric NULL,
  "MaxAllowedValue" numeric NULL,
  "MeasureUnit" varchar(20) NULL,
  "TrustRate" numeric NOT NULL DEFAULT 0,
  "TrustLabel" varchar(40) NULL,
  "TrustExplanation" text NULL,
  "SafetyNotes" text NULL,
  "RejectedReason" text NULL,
  "RecommendationCreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "AcknowledgedAtUtc" timestamptz NULL,
  "ApprovedAtUtc" timestamptz NULL,
  "RejectedAtUtc" timestamptz NULL,
  "ImplementedAtUtc" timestamptz NULL,
  "ClosedAtUtc" timestamptz NULL,
  "AcknowledgedBy" varchar(200) NULL,
  "ApprovedBy" varchar(200) NULL,
  "RejectedBy" varchar(200) NULL,
  "ImplementedBy" varchar(200) NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_Run_Status_Created" ON "AI_Recommendations" ("RunId", "Status", "RecommendationCreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_Product_Status_Created" ON "AI_Recommendations" ("ProductId", "Status", "RecommendationCreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_Practical_Feedback_Created" ON "AI_Recommendations" ("PracticalAdviceAvailable", "FeedbackAllowed", "RecommendationCreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_SuggestedParameter_Created" ON "AI_Recommendations" ("SuggestedParameter", "RecommendationCreatedAtUtc");

CREATE TABLE IF NOT EXISTS "AI_RecommendationFeedback" (
  "Id" uuid PRIMARY KEY,
  "RecommendationId" uuid NOT NULL REFERENCES "AI_Recommendations"("Id") ON DELETE CASCADE,
  "Accepted" boolean NULL,
  "ActionImplemented" boolean NULL,
  "FeedbackType" varchar(120) NULL,
  "SpecialistRole" varchar(80) NULL,
  "FeedbackOutcome" varchar(120) NULL,
  "RejectedReason" text NULL,
  "ResultAfterAction" text NULL,
  "ManagerOperatorComment" text NULL,
  "OutcomeMetricCode" varchar(80) NULL,
  "ValueBefore" numeric NULL,
  "ValueAfter" numeric NULL,
  "OutcomeSuccess" boolean NULL,
  "StoredForLearning" boolean NOT NULL DEFAULT true,
  "UserEmail" varchar(200) NULL,
  "FeedbackAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Recommendation_FeedbackAt" ON "AI_RecommendationFeedback" ("RecommendationId", "FeedbackAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Role_Outcome_FeedbackAt" ON "AI_RecommendationFeedback" ("SpecialistRole", "FeedbackOutcome", "FeedbackAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Type_FeedbackAt" ON "AI_RecommendationFeedback" ("FeedbackType", "FeedbackAtUtc");


-- STEP5 practical advice columns: safe for existing demo databases.
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "PracticalAdviceAvailable" boolean NOT NULL DEFAULT false;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "FeedbackAllowed" boolean NOT NULL DEFAULT false;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "PracticalAdviceReason" varchar(300) NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "PracticalMeasureJson" jsonb NOT NULL DEFAULT '{}'::jsonb;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "SuggestedParameter" varchar(120) NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "CurrentValue" numeric NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "TargetValue" numeric NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "MinAllowedValue" numeric NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "MaxAllowedValue" numeric NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "MeasureUnit" varchar(20) NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "TrustRate" numeric NOT NULL DEFAULT 0;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "TrustLabel" varchar(40) NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "TrustExplanation" text NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "SpecialistRole" varchar(80) NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "FeedbackOutcome" varchar(120) NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "OutcomeMetricCode" varchar(80) NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "ValueBefore" numeric NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "ValueAfter" numeric NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "OutcomeSuccess" boolean NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "StoredForLearning" boolean NOT NULL DEFAULT true;

CREATE TABLE IF NOT EXISTS "AI_RecommendationOutcomes" (
  "Id" uuid PRIMARY KEY,
  "RecommendationId" uuid NOT NULL REFERENCES "AI_Recommendations"("Id") ON DELETE CASCADE,
  "MetricCode" varchar(80) NOT NULL,
  "MetricBefore" numeric NULL,
  "MetricAfter" numeric NULL,
  "Delta" numeric NULL,
  "MeasuredWindowMinutes" integer NOT NULL DEFAULT 0,
  "Successful" boolean NULL,
  "Comment" text NULL,
  "MeasuredAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationOutcomes_Recommendation_Metric_Measured" ON "AI_RecommendationOutcomes" ("RecommendationId", "MetricCode", "MeasuredAtUtc");

CREATE TABLE IF NOT EXISTS "AI_DataQualityIssues" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "LiveWindowFeatureId" uuid NULL REFERENCES "AI_LiveWindowFeatures"("Id") ON DELETE SET NULL,
  "IssueCode" varchar(80) NOT NULL,
  "IssueTitle" varchar(220) NOT NULL,
  "IssueDetail" text NULL,
  "Severity" varchar(20) NOT NULL DEFAULT 'Watch',
  "Status" varchar(40) NOT NULL DEFAULT 'OPEN',
  "DataSource" varchar(80) NULL,
  "MetricCode" varchar(80) NULL,
  "ObservedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "ResolvedAtUtc" timestamptz NULL,
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_DataQualityIssues_Run_Status_Observed" ON "AI_DataQualityIssues" ("RunId", "Status", "ObservedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_DataQualityIssues_Product_Issue_Observed" ON "AI_DataQualityIssues" ("ProductId", "IssueCode", "ObservedAtUtc");


-- Safe quarterly partition maintenance.
-- Creates partitions only when the parent table is partitioned, so legacy non-partitioned dev databases do not fail.
CREATE OR REPLACE FUNCTION bakery_quarter_start(d date)
RETURNS date
LANGUAGE sql
IMMUTABLE
AS $$
  SELECT date_trunc('quarter', d::timestamp)::date;
$$;

CREATE OR REPLACE FUNCTION bakery_is_partitioned_table(parent_table text)
RETURNS boolean
LANGUAGE sql
STABLE
AS $$
  SELECT EXISTS (
    SELECT 1
    FROM pg_partitioned_table pt
    JOIN pg_class c ON c.oid = pt.partrelid
    JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public'
      AND c.relname = parent_table
  );
$$;

CREATE OR REPLACE FUNCTION bakery_ensure_quarter_partitions(parent_table text, base_q date, quarters_ahead int)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
  i int;
  q_start date := bakery_quarter_start(base_q);
  q_end date;
  yr int;
  q int;
  part_name text;
BEGIN
  IF NOT bakery_is_partitioned_table(parent_table) THEN
    RETURN;
  END IF;

  EXECUTE format('CREATE TABLE IF NOT EXISTS %I PARTITION OF %I DEFAULT;', parent_table || '_default', parent_table);

  FOR i IN 0..quarters_ahead LOOP
    q_start := (bakery_quarter_start(base_q) + (i * interval '3 months'))::date;
    q_end := (q_start + interval '3 months')::date;
    yr := EXTRACT(YEAR FROM q_start);
    q := EXTRACT(QUARTER FROM q_start);
    part_name := format('%s_y%sq%s', parent_table, yr, q);

    EXECUTE format(
      'CREATE TABLE IF NOT EXISTS %I PARTITION OF %I FOR VALUES FROM (%L) TO (%L);',
      part_name, parent_table, q_start::text, q_end::text
    );
  END LOOP;
END;
$$;

DO $$
DECLARE
  base_q date := (bakery_quarter_start(current_date) - interval '3 months')::date;
BEGIN
  PERFORM bakery_ensure_quarter_partitions('MeasurementEvents',   base_q, 12);
  PERFORM bakery_ensure_quarter_partitions('VisualDefectEvents', base_q, 12);
  PERFORM bakery_ensure_quarter_partitions('EncoderEvents',       base_q, 12);
  PERFORM bakery_ensure_quarter_partitions('OperatorEvents',      base_q, 12);
END $$;

-- Partition indexes. Loops are no-ops if the parent table is not partitioned.
DO $$
DECLARE
  r record;
BEGIN
  IF bakery_is_partitioned_table('MeasurementEvents') THEN
    FOR r IN SELECT inhrelid::regclass AS child FROM pg_inherits WHERE inhparent = '"MeasurementEvents"'::regclass
    LOOP
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("RunId", "Point", "TsUtc");',
        replace(r.child::text, '"', '') || '_run_point_ts_idx', r.child);
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("TsUtc");',
        replace(r.child::text, '"', '') || '_ts_idx', r.child);
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("PieceUid");',
        replace(r.child::text, '"', '') || '_pieceuid_idx', r.child);
    END LOOP;
  END IF;

  IF bakery_is_partitioned_table('VisualDefectEvents') THEN
    FOR r IN SELECT inhrelid::regclass AS child FROM pg_inherits WHERE inhparent = '"VisualDefectEvents"'::regclass
    LOOP
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("RunId", "TsUtc");',
        replace(r.child::text, '"', '') || '_run_ts_idx', r.child);
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("RunId", "IsDefect", "TsUtc");',
        replace(r.child::text, '"', '') || '_run_isdefect_ts_idx', r.child);
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("RunId", "PieceSeqIndex");',
        replace(r.child::text, '"', '') || '_run_piece_idx', r.child);
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("DefectType", "TsUtc");',
        replace(r.child::text, '"', '') || '_defect_ts_idx', r.child);
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("TsUtc");',
        replace(r.child::text, '"', '') || '_ts_idx', r.child);
    END LOOP;
  END IF;

  IF bakery_is_partitioned_table('EncoderEvents') THEN
    FOR r IN SELECT inhrelid::regclass AS child FROM pg_inherits WHERE inhparent = '"EncoderEvents"'::regclass
    LOOP
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("RunId", "SegmentId", "TsUtc");',
        replace(r.child::text, '"', '') || '_run_seg_ts_idx', r.child);
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("SegmentId", "TsUtc");',
        replace(r.child::text, '"', '') || '_seg_ts_idx', r.child);
    END LOOP;
  END IF;

  IF bakery_is_partitioned_table('OperatorEvents') THEN
    FOR r IN SELECT inhrelid::regclass AS child FROM pg_inherits WHERE inhparent = '"OperatorEvents"'::regclass
    LOOP
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("RunId", "TsUtc");',
        replace(r.child::text, '"', '') || '_run_ts_idx', r.child);
      EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %s ("Type", "TsUtc");',
        replace(r.child::text, '"', '') || '_type_ts_idx', r.child);
    END LOOP;
  END IF;
END $$;

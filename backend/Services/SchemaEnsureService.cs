using Bakery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

/// <summary>
/// Lightweight, idempotent schema upgrades for demo deployments (no EF migrations in this project).
/// Safe to run on every startup.
/// </summary>
public class SchemaEnsureService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SchemaEnsureService> _log;

    public SchemaEnsureService(IServiceScopeFactory scopeFactory, ILogger<SchemaEnsureService> log)
    {
        _scopeFactory = scopeFactory;
        _log = log;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();


            await db.Database.ExecuteSqlRawAsync(@"
CREATE TABLE IF NOT EXISTS ""ShiftCalendars"" (
  ""Id"" uuid PRIMARY KEY,
  ""ShiftCode"" varchar(20) NOT NULL,
  ""ShiftName"" varchar(80) NOT NULL,
  ""StartHour"" integer NOT NULL,
  ""StartMinute"" integer NOT NULL,
  ""DurationMinutes"" integer NOT NULL DEFAULT 480,
  ""IsActive"" boolean NOT NULL DEFAULT true,
  ""SortOrder"" integer NOT NULL DEFAULT 100,
  ""CreatedAtUtc"" timestamptz NOT NULL DEFAULT now(),
  ""CreatedBy"" text NULL,
  ""UpdatedAtUtc"" timestamptz NULL,
  ""UpdatedBy"" text NULL,
  ""Source"" text NOT NULL DEFAULT 'system',
  ""DataStamp"" text NOT NULL DEFAULT md5(random()::text)
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ShiftCalendars_ShiftCode"" ON ""ShiftCalendars"" (""ShiftCode"");
CREATE INDEX IF NOT EXISTS ""IX_ShiftCalendars_IsActive_SortOrder"" ON ""ShiftCalendars"" (""IsActive"", ""SortOrder"");
", cancellationToken);

            // VisualDefectEvents: strict count alignment
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE IF EXISTS \"VisualDefectEvents\" ADD COLUMN IF NOT EXISTS \"PieceSeqIndex\" integer NOT NULL DEFAULT 0;",
                cancellationToken);

            await db.Database.ExecuteSqlRawAsync(
                "CREATE INDEX IF NOT EXISTS \"IX_VisualDefectEvents_Run_Piece\" ON \"VisualDefectEvents\" (\"RunId\", \"PieceSeqIndex\");",
                cancellationToken);

            await db.Database.ExecuteSqlRawAsync(
                "CREATE INDEX IF NOT EXISTS \"IX_VisualDefectEvents_Run_IsDefect_Ts\" ON \"VisualDefectEvents\" (\"RunId\", \"IsDefect\", \"TsUtc\");",
                cancellationToken);

            await db.Database.ExecuteSqlRawAsync(@"
ALTER TABLE IF EXISTS ""VisualDefectEvents"" ADD COLUMN IF NOT EXISTS ""CameraId"" varchar(80) NULL;
ALTER TABLE IF EXISTS ""VisualDefectEvents"" ADD COLUMN IF NOT EXISTS ""ModelVersion"" varchar(120) NULL;
ALTER TABLE IF EXISTS ""VisualDefectEvents"" ADD COLUMN IF NOT EXISTS ""LightingProfile"" varchar(80) NULL;
ALTER TABLE IF EXISTS ""VisualDefectEvents"" ADD COLUMN IF NOT EXISTS ""ReviewStatus"" varchar(40) NOT NULL DEFAULT 'UNREVIEWED';
ALTER TABLE IF EXISTS ""VisualDefectEvents"" ADD COLUMN IF NOT EXISTS ""HumanCorrectedLabel"" varchar(80) NULL;
CREATE INDEX IF NOT EXISTS ""IX_VisualDefectEvents_Camera_Ts"" ON ""VisualDefectEvents"" (""CameraId"", ""TsUtc"");
CREATE INDEX IF NOT EXISTS ""IX_VisualDefectEvents_Model_Ts"" ON ""VisualDefectEvents"" (""ModelVersion"", ""TsUtc"");
", cancellationToken);

            await db.Database.ExecuteSqlRawAsync(
                "CREATE INDEX IF NOT EXISTS \"IX_BatchWasteEvents_Run_WasteType\" ON \"BatchWasteEvents\" (\"RunId\", \"WasteType\");",
                cancellationToken);

            await db.Database.ExecuteSqlRawAsync(
                "CREATE INDEX IF NOT EXISTS \"IX_BatchWasteEvents_Run_WasteType_Ts\" ON \"BatchWasteEvents\" (\"RunId\", \"WasteType\", \"TsUtc\");",
                cancellationToken);

            // Products: analytics travel-time configuration (VIS -> P3)
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE IF EXISTS \"Products\" ADD COLUMN IF NOT EXISTS \"VisToP3Minutes\" integer NULL;",
                cancellationToken);


            await db.Database.ExecuteSqlRawAsync(@"
CREATE TABLE IF NOT EXISTS ""ProductProcessLimits"" (
  ""ProductId"" uuid PRIMARY KEY,
  ""ProoferTemperatureTargetC"" numeric NULL,
  ""ProoferTemperatureMinC"" numeric NULL,
  ""ProoferTemperatureMaxC"" numeric NULL,
  ""ProoferTimeTargetMinutes"" numeric NULL,
  ""ProoferTimeMinMinutes"" numeric NULL,
  ""ProoferTimeMaxMinutes"" numeric NULL,
  ""LineSpeedTargetMps"" numeric NULL,
  ""LineSpeedMinMps"" numeric NULL,
  ""LineSpeedMaxMps"" numeric NULL,
  ""ProductsPerHourTarget"" numeric NULL,
  ""ProductsPerHourMin"" numeric NULL,
  ""ProductsPerHourMax"" numeric NULL,
  ""OvenZone1TemperatureTargetC"" numeric NULL,
  ""OvenZone1TemperatureMinC"" numeric NULL,
  ""OvenZone1TemperatureMaxC"" numeric NULL,
  ""OvenZone2TemperatureTargetC"" numeric NULL,
  ""OvenZone2TemperatureMinC"" numeric NULL,
  ""OvenZone2TemperatureMaxC"" numeric NULL,
  ""OvenZone3TemperatureTargetC"" numeric NULL,
  ""OvenZone3TemperatureMinC"" numeric NULL,
  ""OvenZone3TemperatureMaxC"" numeric NULL,
  ""OvenZone4TemperatureTargetC"" numeric NULL,
  ""OvenZone4TemperatureMinC"" numeric NULL,
  ""OvenZone4TemperatureMaxC"" numeric NULL,
  ""CoolerTemperatureTargetC"" numeric NULL,
  ""CoolerTemperatureMinC"" numeric NULL,
  ""CoolerTemperatureMaxC"" numeric NULL,
  ""FreezerTemperatureTargetC"" numeric NULL,
  ""FreezerTemperatureMinC"" numeric NULL,
  ""FreezerTemperatureMaxC"" numeric NULL,
  ""PackProductsPerBoxTarget"" numeric NULL,
  ""PackProductsPerBoxMin"" numeric NULL,
  ""PackProductsPerBoxMax"" numeric NULL,
  ""PackAverageWeightTargetG"" numeric NULL,
  ""PackAverageWeightMinG"" numeric NULL,
  ""PackAverageWeightMaxG"" numeric NULL,
  ""VisTtlOverrideSeconds"" integer NULL,
  ""CreatedAtUtc"" timestamptz NOT NULL DEFAULT now(),
  ""CreatedBy"" text NULL,
  ""UpdatedAtUtc"" timestamptz NULL,
  ""UpdatedBy"" text NULL,
  ""Source"" text NOT NULL DEFAULT 'system',
  ""DataStamp"" text NOT NULL DEFAULT md5(random()::text),
  CONSTRAINT ""FK_ProductProcessLimits_Products"" FOREIGN KEY (""ProductId"") REFERENCES ""Products""(""Id"") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS ""LineTelemetryEvents"" (
  ""Id"" uuid PRIMARY KEY,
  ""RunId"" uuid NOT NULL,
  ""TsUtc"" timestamptz NOT NULL,
  ""ProoferTemperatureC"" numeric NULL,
  ""ProoferTimeMinutes"" numeric NULL,
  ""LineSpeedMps"" numeric NULL,
  ""ProductsPerHour"" numeric NULL,
  ""OvenZone1TemperatureC"" numeric NULL,
  ""OvenZone2TemperatureC"" numeric NULL,
  ""OvenZone3TemperatureC"" numeric NULL,
  ""OvenZone4TemperatureC"" numeric NULL,
  ""CoolerTemperatureC"" numeric NULL,
  ""FreezerTemperatureC"" numeric NULL,
  ""AmbientTemperatureC"" numeric NULL,
  ""AmbientHumidityPct"" numeric NULL,
  ""SourceDeviceId"" varchar(80) NOT NULL DEFAULT 'unknown',
  ""CreatedAtUtc"" timestamptz NOT NULL DEFAULT now(),
  ""CreatedBy"" text NULL,
  ""UpdatedAtUtc"" timestamptz NULL,
  ""UpdatedBy"" text NULL,
  ""Source"" text NOT NULL DEFAULT 'system',
  ""DataStamp"" text NOT NULL DEFAULT md5(random()::text),
  CONSTRAINT ""FK_LineTelemetryEvents_Runs"" FOREIGN KEY (""RunId"") REFERENCES ""Runs""(""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_LineTelemetryEvents_Run_Ts"" ON ""LineTelemetryEvents"" (""RunId"", ""TsUtc"");

CREATE TABLE IF NOT EXISTS ""PackagingLoadEvents"" (
  ""Id"" uuid PRIMARY KEY,
  ""RunId"" uuid NOT NULL,
  ""TsUtc"" timestamptz NOT NULL,
  ""ProductsInBox"" integer NOT NULL,
  ""TargetProductsInBox"" integer NOT NULL,
  ""SourceDeviceId"" varchar(80) NOT NULL DEFAULT 'unknown',
  ""CreatedAtUtc"" timestamptz NOT NULL DEFAULT now(),
  ""CreatedBy"" text NULL,
  ""UpdatedAtUtc"" timestamptz NULL,
  ""UpdatedBy"" text NULL,
  ""Source"" text NOT NULL DEFAULT 'system',
  ""DataStamp"" text NOT NULL DEFAULT md5(random()::text),
  CONSTRAINT ""FK_PackagingLoadEvents_Runs"" FOREIGN KEY (""RunId"") REFERENCES ""Runs""(""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_PackagingLoadEvents_Run_Ts"" ON ""PackagingLoadEvents"" (""RunId"", ""TsUtc"");

CREATE TABLE IF NOT EXISTS ""PackagingWeightEvents"" (
  ""Id"" uuid PRIMARY KEY,
  ""RunId"" uuid NOT NULL,
  ""TsUtc"" timestamptz NOT NULL,
  ""WeightG"" numeric NOT NULL,
  ""SourceDeviceId"" varchar(80) NOT NULL DEFAULT 'unknown',
  ""CreatedAtUtc"" timestamptz NOT NULL DEFAULT now(),
  ""CreatedBy"" text NULL,
  ""UpdatedAtUtc"" timestamptz NULL,
  ""UpdatedBy"" text NULL,
  ""Source"" text NOT NULL DEFAULT 'system',
  ""DataStamp"" text NOT NULL DEFAULT md5(random()::text),
  CONSTRAINT ""FK_PackagingWeightEvents_Runs"" FOREIGN KEY (""RunId"") REFERENCES ""Runs""(""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_PackagingWeightEvents_Run_Ts"" ON ""PackagingWeightEvents"" (""RunId"", ""TsUtc"");

ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""ProoferTemperatureTargetC"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""ProoferTimeTargetMinutes"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""LineSpeedTargetMps"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""ProductsPerHourTarget"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""OvenZone1TemperatureTargetC"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""OvenZone2TemperatureTargetC"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""OvenZone3TemperatureTargetC"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""OvenZone4TemperatureTargetC"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""CoolerTemperatureTargetC"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""FreezerTemperatureTargetC"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""PackProductsPerBoxTarget"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""PackAverageWeightTargetG"" numeric NULL;
ALTER TABLE IF EXISTS ""ProductProcessLimits"" ADD COLUMN IF NOT EXISTS ""VisTtlOverrideSeconds"" integer NULL;
", cancellationToken);

            // AnalyticsBuckets20 persisted rollups
            await db.Database.ExecuteSqlRawAsync(@"

ALTER TABLE IF EXISTS ""MeasurementEvents"" ADD COLUMN IF NOT EXISTS ""DoughTemperatureC"" numeric NULL;
ALTER TABLE IF EXISTS ""LineTelemetryEvents"" ADD COLUMN IF NOT EXISTS ""AmbientTemperatureC"" numeric NULL;
ALTER TABLE IF EXISTS ""LineTelemetryEvents"" ADD COLUMN IF NOT EXISTS ""AmbientHumidityPct"" numeric NULL;

CREATE TABLE IF NOT EXISTS ""AnalyticsBuckets20"" (
  ""Id"" uuid NOT NULL,
  ""RunId"" uuid NOT NULL,
  ""BucketStartUtc"" timestamptz NOT NULL,
  ""BucketEndUtc"" timestamptz NOT NULL,
  ""Positions"" integer NOT NULL,
  ""P1StartPieceSeq"" integer NOT NULL,
  ""P1EndPieceSeq"" integer NOT NULL,
  ""P1PieceCount"" integer NOT NULL,
  ""P2PieceCount"" integer NOT NULL,
  ""IsFinal"" boolean NOT NULL,
  ""P1Json"" jsonb NOT NULL,
  ""P2Json"" jsonb NOT NULL,
  ""VisParetoJson"" jsonb NOT NULL,
  ""P3Json"" jsonb NOT NULL,
  ""CreatedAtUtc"" timestamptz NOT NULL,
  ""CreatedBy"" text NULL,
  ""UpdatedAtUtc"" timestamptz NULL,
  ""UpdatedBy"" text NULL,
  ""Source"" text NOT NULL,
  ""DataStamp"" text NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""UX_AnalyticsBuckets20_Run_Bucket"" ON ""AnalyticsBuckets20"" (""RunId"", ""BucketStartUtc"");
CREATE INDEX IF NOT EXISTS ""IX_AnalyticsBuckets20_Run"" ON ""AnalyticsBuckets20"" (""RunId"");
CREATE INDEX IF NOT EXISTS ""IX_AnalyticsBuckets20_Bucket"" ON ""AnalyticsBuckets20"" (""BucketStartUtc"");
", cancellationToken);

            _log.LogInformation("[SchemaEnsure] OK");
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "[SchemaEnsure] failed (continuing)");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

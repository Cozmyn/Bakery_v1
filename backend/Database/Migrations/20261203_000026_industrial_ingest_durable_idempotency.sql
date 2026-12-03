-- Durable atomic batch receipts and time-independent industrial event identities.
-- No existing measurement or production history is deleted or rewritten.
CREATE TABLE IF NOT EXISTS "AcquisitionIngestReceipts" (
  "BatchId" uuid PRIMARY KEY,
  "EdgeNodeId" text NOT NULL,
  "PayloadHash" text NOT NULL,
  "CommittedAtUtc" timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS "AcquisitionEventKeys" (
  "Kind" text NOT NULL,
  "RunId" uuid NOT NULL,
  "DeviceKey" text NOT NULL,
  "Sequence" bigint NOT NULL,
  PRIMARY KEY ("Kind", "RunId", "DeviceKey", "Sequence")
);

INSERT INTO "AcquisitionEventKeys" ("Kind", "RunId", "DeviceKey", "Sequence")
SELECT DISTINCT 'measurement', "RunId", "DeviceKey", "AcquisitionSequence"
FROM "MeasurementEvents"
WHERE "RunId" IS NOT NULL AND "DeviceKey" IS NOT NULL AND "AcquisitionSequence" IS NOT NULL
ON CONFLICT DO NOTHING;

INSERT INTO "AcquisitionEventKeys" ("Kind", "RunId", "DeviceKey", "Sequence")
SELECT DISTINCT 'visual', "RunId", "DeviceKey", "InspectionSequence"
FROM "VisualDefectEvents"
WHERE "RunId" IS NOT NULL AND "DeviceKey" IS NOT NULL AND "InspectionSequence" IS NOT NULL
ON CONFLICT DO NOTHING;

INSERT INTO "AcquisitionEventKeys" ("Kind", "RunId", "DeviceKey", "Sequence")
SELECT DISTINCT 'encoder', "RunId", "EncoderId", "Sequence"
FROM "EncoderEvents"
WHERE "RunId" IS NOT NULL AND "EncoderId" IS NOT NULL AND "Sequence" IS NOT NULL
ON CONFLICT DO NOTHING;

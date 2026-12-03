-- Stop industrial ingest before rolling back; dropping receipts removes retry history.
DROP TABLE IF EXISTS "AcquisitionEventKeys";
DROP TABLE IF EXISTS "AcquisitionIngestReceipts";

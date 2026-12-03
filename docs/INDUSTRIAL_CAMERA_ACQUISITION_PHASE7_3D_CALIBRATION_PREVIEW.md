# Industrial camera acquisition Phase 7 - Admin 3D calibration preview

## Purpose

Phase 7 adds an admin-only, non-live 3D calibration preview for the three Ruler acquisition points:

- `P1_RULER`
- `P2_RULER`
- `P3_RULER`

The preview is for testing, calibration and camera alignment. It is not a production measurement source, does not replace per-piece acquisition metrics, and must not be used by normal operators.

## Safety and load controls

The preview is disabled by default.

When disabled:

- the frontend does not poll preview snapshots;
- the backend only exposes admin-protected proxy endpoints;
- the Edge preview store immediately returns without collecting, decimating or segmenting preview samples;
- no browser connects directly to cameras, GigE Vision, GenICam or camera subnets.

When paused:

- the current rendered snapshot remains visible to the admin;
- Edge does not update the preview buffer;
- the frontend stops periodic snapshot polling.

When resumed:

- the admin can request the next full product-line snapshot;
- the Edge store updates only after the Ruler adapter marks a full line complete.

## Edge SDK contract

The real SICK SDK adapter must populate `RulerFrameBufferEnvelope.PreviewSamples` only when calibration preview is enabled. These samples must be decimated height-map points, not continuous raw point clouds.

The real line/piece segmenter must set one of the following when a full product-line window has been read:

- `RulerFrameBufferEnvelope.IsLineComplete = true`; or
- `SdkMetadata["LineComplete"] = "true"`.

If the SDK adapter does not provide preview samples, the Edge endpoint returns `WAITING_FOR_SDK_PREVIEW_SAMPLES`. The system does not invent fake 3D data.

## Piece detection for calibration preview

The preview uses a calibration piece candidate detector for P1/P2/P3:

- minimum piece height: `10.0 mm`;
- default inactive profile gap: `4` profiles;
- default X-cluster gap: `30.0 mm`;
- minimum candidate point count: `8`.

This allows several pieces in the line to be identified as separate local calibration candidates when they are separated along Y/profile windows or X clusters. The local candidate ID is not a production piece UID; production piece identity remains owned by the normal Edge segmentation and backend ingest pipeline.

## Admin UI

The `/acquisition` page now includes an admin-only panel with:

- Ruler camera selection for P1/P2/P3;
- enable / disable preview;
- pause current view;
- resume;
- take next full line;
- manual refresh of the current snapshot;
- zoom in/out;
- turn left/right;
- pitch up/down;
- show/hide all axes;
- piece candidate table.

Normal operator roles do not render this panel.

## Backend API

All backend endpoints are protected with `AdminOnly` and proxy through the backend to the Edge service:

- `GET /acquisition/calibration-3d`
- `GET /acquisition/calibration-3d/{deviceKey}/snapshot`
- `POST /acquisition/calibration-3d/enable`
- `POST /acquisition/calibration-3d/disable`
- `POST /acquisition/calibration-3d/pause`
- `POST /acquisition/calibration-3d/resume`
- `POST /acquisition/calibration-3d/request-next-line`

## Edge API

The Edge service exposes matching local endpoints under `/api/edge/calibration-3d`. Control calls require the configured Edge control header. The backend default was aligned to `AcquisitionEngineer` so it matches the Edge service default.

## Database impact

No new PostgreSQL tables are added. Preview point samples are held in Edge memory only and are generated from the SDK adapter's decimated samples. Continuous raw point clouds remain outside PostgreSQL.

## Remaining hardware validation

Real 3D preview readiness still requires hardware validation on the industrial Edge PC:

1. Install SICK 3D Stream SDK / GenIStream / GenTL.
2. Verify that each Ruler adapter can populate `PreviewSamples` only when preview is enabled.
3. Verify that line-complete boundaries are emitted only after a full product-line window is read.
4. Verify CPU, memory and network load with preview disabled, enabled, paused and resumed.
5. Confirm multiple pieces over 10 mm height are detected as separate calibration candidates on P1, P2 and P3.

## Phase 8 addendum: per-piece detail quality in the 3D preview

The admin 3D calibration preview now reports, for each detected P1/P2/P3 piece candidate, the number of overlapping SDK frame buffers, the distinct profile count, achieved detail spacing in millimeters, the requested detail target (`<= 0.500 mm` unless configured otherwise), and a quality score/grade comparing actual spacing to the target. This remains preview-only calibration evidence and is not used as a substitute for persisted production `PieceAcquisitionMetric` records.

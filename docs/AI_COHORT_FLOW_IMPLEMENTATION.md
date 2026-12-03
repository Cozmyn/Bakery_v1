# AI Cohort Flow implementation

This package adds an advisory-only AI Cohort Flow layer. It does not control PLC, SCADA, HMI, recipes, machines, line speed, or any production setting. All output is text/data for authorized human review.

## Cohort calculation

P1 defines the physical cohort. `POST /ai-advisor/cohorts/latest-20m` reads P1 `MeasurementEvent` rows in `[BucketStartUtc, BucketEndUtc)`, derives `PieceSeqStart` and `PieceSeqEnd`, then maps P2 and VIS/VIES by the same `PieceSeqIndex` range. P3 is strict when P3 rows exist for the same `PieceSeqIndex`; otherwise it uses a configured time delay and marks matching as `Inferred`/`NotAvailable`.

## P3 to packaging matching

Packaging has no bread identity. `AIPackagingCohortMatcherService` therefore uses inferred time and count matching: P3 window + configured delay, chronological `PackagingLoadEvent`, chronological `PackagingWeightEvent`, and product-count coverage tolerance. It stores details in `PackagingMatchJson` and always states the limitation.

## TrustRate

TrustRate is deterministic and combines data completeness, strict/inferred matching, event volume, downstream maturity, packaging availability, and partial data penalties. Early and incomplete windows produce low trust.

## Underweight/full-box loss

If a matched box is below `PackAverageWeightMinG`, the potential loss is the full matched box weight:

`UnderweightFullBoxLossKg = sum(BoxWeightG where BoxWeightG < PackAverageWeightMinG) / 1000`

Value is calculated only when product economic data exists. Missing value data remains null.

## Giveaway

Giveaway is calculated against `PackAverageWeightTargetG`:

`GiveawayKg = sum(max(0, BoxWeightG - PackAverageWeightTargetG)) / 1000`

## Expected output

`AIFineTunePredictionService` produces a deterministic expected-after-adjustment object from the latest cohort and masterdata limits. It is intentionally conservative and marks low-trust predictions when packaging is partial/inferred.

## Remaining limitations

- Packaging matching remains inferred because the schema does not include bread identity at packaging.
- P3 row impact is inferred when P3 does not carry row/position linkage.
- .NET build/test execution was not possible in this container because the `dotnet` SDK is not installed.
- Frontend TypeScript typecheck/build and frontend tests were executed successfully after installing npm dependencies locally.

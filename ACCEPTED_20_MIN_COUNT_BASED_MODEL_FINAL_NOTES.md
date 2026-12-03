# Accepted 20-minute count-based production model

This correction implements the line model specified by the user and removes attempts to invent unavailable product identity after P2.

## Final model

- P1 defines the 20-minute AI cohort.
- P2 is strict one-to-one with P1 because layout/order is preserved.
- VIS/VIES is a delayed count/time cohort after P2. All P1/P2 products are expected to pass VIS quickly, but order can shuffle by seconds. VIS is used for cohort-level defect rate, not one-to-one lineage.
- P3 is a delayed count/time cohort after VIS. Manual sorting can remove products before P3. The difference between VIS count and P3 count is manual-sort loss estimate when the P3 window is plausible.
- Packaging is count-based from P3 output. It is not an independent time-window match.

## Packaging rule

```
ProductsPerBox = masterdata PackProductsPerBoxTarget
ExpectedFullBoxCount = floor(P3Count / ProductsPerBox)
RemainingLooseProducts = P3Count % ProductsPerBox
```

Box weights are selected chronologically by expected box index within the run, anchored by cumulative P3 output before the cohort.

Example:

```
P3Count = 350
ProductsPerBox = 5
ExpectedFullBoxCount = 70
RemainingLooseProducts = 0
```

Only complete boxes are used for average box weight, underweight risk, giveaway, and known packaging loss. Loose products are reported separately and not forced into a full box.

## Important limitations

- There is still no bread-to-box identity.
- If a 20-minute cohort starts or ends inside a packaging box, boundary carryover is reported and packaging quality is reduced.
- If there are not enough box weights for `ExpectedFullBoxCount`, packaging remains partial and advice must be blocked.
- Economic values remain partial if mechanical packaging reject value is unavailable in the schema.

## Advisory-only boundary

AI Advisor remains text-only. It does not write PLC, SCADA, HMI, recipes, machines, line speed, packaging settings, or production controls.

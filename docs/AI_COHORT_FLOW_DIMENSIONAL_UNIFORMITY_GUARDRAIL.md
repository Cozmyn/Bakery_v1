# IMPORTANT — Dimensional Uniformity and Packaging Loss Guardrail

This project must keep the accepted 10-minute P1-anchored cohort model and must also evaluate product dimensional uniformity at the same time as the 10-minute P1-anchored yield review.

## Non-negotiable production logic

- P1 defines the 10-minute P1-anchored physical production cohort.
- P2 is checked strict one-to-one against P1 because product layout/order is preserved.
- VIS/VIES is evaluated by count/time for the same cohort; order may shuffle, but no products are expected to be lost before VIS.
- P3 is evaluated by count/time after VIS/manual sorting. Products may be removed before P3.
- Packaging is derived from P3Count / ProductsPerBox from masterdata, then box-weight records are used for the expected full boxes.

## Dimensional uniformity must run together with yield/packaging analysis

The AI must check whether products in P1/P2 are dimensionally similar across the same row/lane positions:

- middle vs sides;
- left side vs right side;
- individual row/position outliers;
- average volume/dimensions per RowIndex + PosInRow.

This must be based primarily on product dimensions/volume, not estimated weight, because density can be wrong. Large dimensional variation creates mixed product sizes and can force packaging overweight giveaway or underweight boxes.

## P3 masterdata dimensional limits

P3 compliance must be checked against product dimensional masterdata/tolerances:

- length min/max;
- width min/max;
- height min/max;
- volume min/max when available.

Do not use estimated product weight as the main P3 acceptance rule. The bread must fit the P3 dimensional limits. If dimensions are outside masterdata limits, fix dimensions before trying to optimize packaging weight.

## Optimization target

The target is not simply “lower box weight”. The correct optimization target is:

1. keep P1/P2 dimensions uniform across row/lane positions;
2. keep P3 dimensions inside masterdata min/max limits;
3. reduce VIS defects and manual sorting loss;
4. minimize box overweight/giveaway;
5. never allow underweight boxes, because a box below minimum can become full-box loss.

Fine-tuning advice must consider these signals together. If P1/P2 dimensional variation is high or P3 dimensions are outside masterdata, advice should prioritize dimensional correction rather than packaging target reduction.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.

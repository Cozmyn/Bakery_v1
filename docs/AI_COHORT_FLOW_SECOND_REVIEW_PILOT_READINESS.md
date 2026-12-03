# AI Cohort Flow - Second Review Pilot Readiness

## Current physical-flow model

- P1 -> P2 is strict one-to-one because product layout is preserved.
- VIS/VIES is time-window inferred because product order is randomized after P2.
- P3 is time-window inferred because manual sorting after VIS can remove products before P3.
- P3 -> packaging is inferred by time + count only; there is no bread-to-box identity.

## Pilot gates before operator-facing use

1. Run backend `dotnet build` and `dotnet test` in a .NET 8 environment.
2. Run the SQL migrations on a PostgreSQL clone and verify rollback scripts.
3. Verify that `EvidenceJson.dataQuality.score` is present for newly created AI cohorts.
4. Verify that `PackagingMatchJson.packagingQualityScore` is present for cohorts with packaging events.
5. Confirm that `fine-tune/advice` blocks partial, immature, weak-packaging, low-trust, unstable, and high-risk-underweight cohorts.
6. Use `GET /ai-advisor/fine-tune/no-advice-analytics` during shadow-mode to track why advice is blocked.
7. Keep all recommendations advisory-only and manually approved.

## Shadow-mode monitoring

Track these daily during pilot:

- number of stale incomplete cohorts;
- number of weak/ambiguous packaging matches;
- repeated no-advice reasons;
- average data-quality score;
- number of low-trust cohorts;
- number of JSON parse warnings in UI;
- number of recommendations created;
- verification outcome after 20/40/60 minutes.

## World-class next increments

- Cohort lineage graph.
- Confidence heatmap per stage.
- Learned packaging delay distribution per product/shift.
- Recommendation lifecycle: proposed -> reviewed -> accepted/rejected -> verified.
- Golden replay tests using real fixture data.
- False-advice monitoring and operator feedback loop.

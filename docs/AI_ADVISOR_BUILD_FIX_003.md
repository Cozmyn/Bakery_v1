# AI Advisor build/runtime fix 003

Fixes a runtime 500 on `GET /ai-advisor/readiness` caused by summary queries that converted enum values to strings inside EF Core SQL projections.

Changes:

- Moved enum `.ToString()` conversions out of EF Core query translation and into in-memory projection after `ToListAsync()`.
- Hardened the readiness endpoint with safe count/summary wrappers so a single diagnostic summary failure does not make the full page fail with HTTP 500.
- Kept the advisory-only boundary unchanged: the AI Advisor reads production data and writes AI analysis records only.

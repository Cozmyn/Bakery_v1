# Project Audit and Upgrade Report

## Executive summary

This project is an industrial bakery operations platform with a React/Vite frontend, a .NET 8 Web API backend, PostgreSQL event storage, Redis-backed sessions/cache, Dockerized deployment, reporting/OEE modules, alerting, and an AI Advisor workflow. The architecture is substantially more mature than a prototype: it includes role-based access, production configuration gates, CSRF/session hardening, audit logs, health checks, observability hooks, DB migrations, and a frontend test/build pipeline.

The upgrade in this package focuses on low-risk frontend and reporting improvements. Existing endpoints and business logic were preserved. The main user-facing change is that dashboards and reports now turn raw KPIs into clearer decision signals: what is happening, why it matters, and what the user should inspect next.

## Technologies identified

- Frontend: React 18, TypeScript, Vite, Recharts, custom CSS design system, Nginx static production serving.
- Backend: .NET 8 Web API, Entity Framework Core, Npgsql/PostgreSQL, JWT bearer authentication, HttpOnly refresh-cookie sessions, Redis, Serilog, OpenTelemetry, prometheus-net, Swagger in development.
- Database: PostgreSQL with partitioned raw event tables, versioned SQL migrations, analytics buckets, OEE/reporting support tables, audit and AI Advisor tables.
- Infrastructure: Docker Compose profiles for development, demo, production, TLS proxy, database migration dry runs, Prometheus/Grafana observability.
- Testing: Node test runner for frontend checks and xUnit test project for backend/domain tests.

## Audit highlights

### Frontend and UX/UI

Strengths:
- Existing shell already supports role-aware navigation, keyboard shortcuts, kiosk mode, theme toggle, skeleton loaders, and lazy chart modules.
- Frontend avoids storing auth or refresh tokens in localStorage.
- UI has a consistent token-based visual system and reusable components.

Weak points found:
- Reports exposed useful data but did not consistently translate it into actions for operators, managers, or engineers.
- Several report views had weak empty/loading states.
- CSV/PDF export code bypassed the shared API client and therefore did not use the same cookie/refresh behavior as normal API calls.
- Some copy is mixed Romanian/English and not fully routed through the i18n layer.
- CSS has accumulated some repeated overrides and inline styles that should be normalized over time.

### Backend and API

Strengths:
- API has role policies, production fail-fast validation, CSRF middleware, rate limiting, ProblemDetails, audit middleware, health/readiness endpoints, and observability wiring.
- Report endpoints clamp query parameters such as days and bucket minutes.
- Backend code uses async EF queries and many AsNoTracking projections for read-heavy reports.

Weak points / suggestions:
- End-to-end API validation with a live PostgreSQL/Redis environment should be part of release evidence for any future backend change.
- Some reporting endpoints still compute complex aggregates on demand; for larger production datasets, continue moving repeated calculations into persisted rollups/materialized reporting structures.
- The product benchmark in the current Improvement report uses the first product found in the selected range; a product selector would be more transparent.

### Database

Strengths:
- Raw event retention is explicit.
- Heavy event tables are partitioned by timestamp.
- Important reporting indexes exist on run/time/point/defect dimensions.
- Versioned migrations and rollbacks are present.

Weak points / suggestions:
- Keep validating that all EF model indexes match the production SQL schema/migrations.
- For future BI, add a stable semantic reporting layer or documented warehouse views for shift, product, defect, loss, and operator-event facts.
- Consider materialized daily/shift summaries if report latency grows with real production volume.

### Security

Strengths:
- Access tokens are memory-only in the frontend; refresh sessions use HttpOnly cookies.
- CSRF double-submit protection is implemented for unsafe methods.
- Production configuration validator blocks placeholder secrets, localhost origins, insecure cookies, unsafe demo seed behavior, and unsafe migration modes.
- Nginx config includes several useful security headers and CSP.

Weak points / suggestions:
- Development/demo files intentionally contain placeholder/demo secrets. Keep the current production fail-fast gate and CI checks active.
- Make sure external TLS, cookie domain, OIDC settings, and allowed origins are tested in the real deployment environment.
- Continue reviewing CSP as the app evolves, especially if external charting, telemetry, or LLM services are added.

### Performance

Strengths:
- Frontend lazy-loads several large pages/chart modules.
- Build output separates React and chart vendor chunks.
- Backend uses health checks, Redis, partitioned event tables, and targeted indexes.

Weak points / suggestions:
- Recharts vendor chunk is the largest frontend asset; keep chart pages lazy and consider more granular chart imports or a lighter chart package only if bundle size becomes user-visible.
- Some dense analytics views can still become visually heavy on mobile; future work should add user-controlled density, filters, and drill-down rather than rendering every detail at once.

## Code changes made

- `frontend/src/components/api.ts`
  - Added `apiDownload()` for CSV/PDF downloads.
  - Downloads now use `credentials: include`, support access-token refresh on 401, retry CSRF token refresh where relevant, and honor `Content-Disposition` filenames.

- `frontend/src/pages/reports.tsx`
  - Replaced direct `fetch()` export logic with `apiDownload()`.
  - Preserves existing CSV/PDF endpoints and filenames.

- `frontend/src/components/ui.tsx`
  - `DataTable` now provides a consistent default empty state when a dataset has no rows.

- `frontend/src/pages/reportsSections.tsx`
  - Added decision-oriented report components.
  - Added run report “What needs attention” cards derived from OEE, segment, defect, giveaway, and loss data.
  - Added trend readout cards for latest bucket, previous comparison, top defect, and top downtime.
  - Added Pareto action focus cards.
  - Added Improvement opportunities cards for giveaway cost, worst giveaway run, recipe drift, and benchmark trend.
  - Improved loading and empty states across report views.
  - Fixed duplicate React table key in the OEE totals columns.

- `frontend/src/pages/reportsCharts.tsx`
  - Improved chart readability with grids, percent axis formatting, active points, connect-null handling, a guide reference line, visible Pareto labels, and dual axes for mixed waste/giveaway units.

- `frontend/src/pages/dashboard.tsx`
  - Upgraded the management dashboard with a status hero, recommended focus, KPI cards, and decision signals with next actions.
  - Kept the same `/live/summary` API contract.

- `frontend/src/styles/app.css`
  - Added styling for decision panels, dashboard hero, dashboard KPI cards, action signals, empty report hints, and responsive behavior.

- `frontend/src/components/api.test.mjs`
  - Added a source-level test proving the new download helper uses cookie credentials and access-token refresh behavior.

## Validation performed

Frontend validation completed successfully:

```bash
cd frontend
npm ci
npm run typecheck
npm test
npm run build
```

Results:
- `npm ci`: succeeded, 69 packages installed, 0 vulnerabilities reported by npm audit.
- `npm run typecheck`: succeeded.
- `npm test`: 21 tests passed, 0 failed.
- `npm run build`: succeeded. The build kept the chart vendor bundle lazy and produced production assets successfully.

Backend validation limitation:
- The current execution environment does not include the .NET SDK, so `dotnet test` could not be run here. The backend test project and CI workflow are present in the repository and should be run in a .NET 8-enabled environment.

## Prioritized next improvements

### Critical

- Run full backend tests and migration dry-run in a .NET 8 + PostgreSQL + Redis environment before production deployment.
- Perform a real browser smoke test with Docker Compose: login, refresh token rotation, CSV/PDF export, report navigation, live dashboard, alerts, and AI Advisor pages.
- Confirm production environment variables use real HTTPS origins and non-default secrets.

### Important

- Add product and line filters to Improvement and benchmark reports.
- Add report-level loading/error retry actions without requiring full page reloads.
- Add API response contract tests for high-value reporting endpoints used by dashboards and charts.
- Normalize mixed-language UI text through the existing i18n structure.

### Recommended

- Add materialized reporting views or persisted shift/day aggregates once production data volume grows.
- Add Playwright or similar browser tests for report exports, charts, and responsive layouts.
- Continue reducing inline styles into reusable CSS utility classes.
- Add configurable KPI targets per product/line/shift rather than fixed UI guide thresholds.

### Nice to have

- Add drill-down links from decision cards directly into the exact OEE, Pareto, Explain why, or Alerts view.
- Add user-customizable dashboard tiles by role.
- Add annotations on charts for major operator events or changeovers.
- Add printable executive report pages for managers.

## Product vision

The strongest product direction is to make the application a role-aware production intelligence cockpit:

- Operators should see simple next actions: acknowledge the alert, check the defect mode, inspect the weak segment, or verify packaging weights.
- Engineers should see evidence and diagnostics: OEE decomposition, speed/stop correlations, proofing and recipe variance, calibration stability, and raw audit trail links.
- Managers should see value: monetized losses, top recurring issues, trend direction, shift/product comparisons, and improvement opportunity ranking.
- Admins should see governance: users, audit logs, product master data quality, production readiness checks, and AI Advisor validation status.

The changes in this package move the frontend in that direction without changing backend contracts or machine-control behavior.

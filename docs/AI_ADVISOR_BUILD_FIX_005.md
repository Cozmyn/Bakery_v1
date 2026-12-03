# Build/runtime fix 005

This patch improves local diagnostics for the dashboard `/live/summary` endpoint.

Changes:
- Reduced EF SQL command logging noise by setting `Microsoft.EntityFrameworkCore.Database.Command` to `Warning`.
- Hardened `GET /live/summary` so unexpected errors return a JSON 500 payload with `error`, `detail`, `exceptionType`, and `traceId` instead of appearing in the browser as `ERR_EMPTY_RESPONSE`.
- Kept the AI Advisor advisory-only behavior unchanged.

If `/live/summary` still fails, the browser or Swagger should now show a readable JSON error instead of an empty response.

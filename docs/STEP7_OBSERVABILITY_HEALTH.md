# Step 7 - Observability and Health Model

## Scope

This step adds the production observability baseline requested by the reviews:

- liveness and readiness endpoints
- PostgreSQL and Redis readiness checks
- background-worker heartbeat monitoring
- structured JSON request logging
- correlation ID propagation
- Prometheus metrics endpoint
- OpenTelemetry tracing scaffold
- optional Prometheus/Grafana stack
- smoke-test coverage for backend health and metrics

This does not split background jobs into a separate worker process yet. That belongs to the next architecture-hardening step.

## Backend endpoints

| Endpoint | Purpose | Auth |
|---|---|---|
| `/health/live` | Process liveness check for Docker/Kubernetes/load balancers | Anonymous |
| `/health/ready` | Readiness check covering PostgreSQL, Redis, and background-worker heartbeats | Anonymous |
| `/metrics` | Prometheus metrics scrape endpoint | Anonymous by default; restrict at the network/reverse-proxy level in production |

Readiness returns JSON with check status, duration, descriptions, and trace ID.

## Background-worker health

The following hosted services now report success/failure heartbeats through `BackgroundWorkerMonitor`:

- `LineMonitoringService`
- `TrackingJobService`
- `RunClosingService`
- `AlertingService`
- `AIAdvisorLiveMonitorHostedService`

The readiness check applies these thresholds:

- `Observability:WorkerStartupGraceSeconds`
- `Observability:WorkerStaleSeconds`
- `Observability:WorkerFailureThreshold`

A stale worker produces `Degraded`; repeated failures beyond threshold produce `Unhealthy`.

## Structured logs

Serilog is now configured for compact JSON console output. Request logs include:

- trace ID
- correlation ID
- user identity/email when available
- path
- status code
- elapsed time

Clients may send `X-Correlation-ID`; otherwise the backend uses the request trace identifier and echoes it back in the response.

## Metrics

The backend exposes standard prometheus-net ASP.NET metrics plus custom worker metrics:

- `bakery_worker_cycles_total{worker,outcome}`
- `bakery_worker_last_success_timestamp_seconds{worker}`
- `bakery_worker_consecutive_failures{worker}`

An optional local/staging stack is available:

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml up -d --build
```

Prometheus: `http://localhost:9090`  
Grafana: `http://localhost:3000`

A starter dashboard is stored at:

```text
infra/grafana/dashboards/bakery-observability-dashboard.json
```

## Tracing

OpenTelemetry ASP.NET Core and HttpClient tracing are wired. To export traces, set:

```text
OBSERVABILITY__OTLPENDPOINT=http://otel-collector:4317
```

If no OTLP endpoint is configured, tracing instrumentation is registered but no remote exporter is used.

## Docker health checks

The backend Docker runtime now installs `curl` so Compose health checks can call the backend health endpoints.

Development Compose uses:

```text
/health/live
```

Production Compose uses:

```text
/health/ready
```

## Production guidance

- Keep `/metrics` and health endpoints private behind the factory/VPN/reverse-proxy network.
- Scrape `/metrics` from Prometheus or the customer's monitoring platform.
- Forward JSON logs to Loki, Elasticsearch, Azure Log Analytics, Datadog, or the customer's SIEM.
- Configure an OTLP collector before claiming distributed tracing is active in production.
- Alert on:
  - `/health/ready` non-healthy status
  - HTTP 5xx rate
  - P95 request latency
  - worker consecutive failures
  - stale worker heartbeat
  - Redis/DB readiness failure

## Validation evidence added

- CI smoke check now tests `/health/live`, `/health/ready`, and `/metrics` when `BACKEND_URL` is provided.
- Unit tests added for background-worker health behavior.
- Production configuration validation blocks explicitly disabled metrics.

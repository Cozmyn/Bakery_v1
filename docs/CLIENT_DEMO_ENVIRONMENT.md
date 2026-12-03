# Client Demo Environment

This package includes a separate client-demo deployment that can be used for sales presentations, pilot workshops, and realistic testing without touching production data.

## Isolation guarantees

The demo stack is intentionally separate from production:

- Compose project name: `bakery_ai_demo`
- Database volume: `bakery_ai_demo_bakery_demo_db_data`
- Redis volume: `bakery_ai_demo_bakery_demo_redis_data`
- Caddy volumes: `bakery_ai_demo_bakery_demo_caddy_data` and `bakery_ai_demo_bakery_demo_caddy_config`
- Demo database name: `bakery_demo`
- Demo database port on the host: `55432`
- Demo API direct port: `6181`
- Demo frontend direct port: `6173`
- Demo HTTPS presentation URL: `https://localhost:6443`
- Environment name: `Demo`, not `Production`
- Demo seed enabled only in `.env.demo`

The demo environment uses its own cookies (`bakery_demo_refresh`, `bakery_demo_csrf`) so browser sessions are separate from production sessions.

## Start the demo

```bash
./scripts/demo/demo_up.sh
```

Open:

```text
https://localhost:6443
```

Caddy uses an internal/self-signed certificate for localhost. Your browser may show a certificate warning the first time. This is expected for a local demo. For a hosted client demo, replace the Caddy address and certificate mode with a real domain and certificate.

## Login accounts

Demo only:

```text
Admin:    admin@local / Admin
Operator: operator@local / Operator
```

These credentials are blocked in `Production` by the production seed hardening logic. Do not copy `.env.demo` values into production.

## Start live production simulation

After the stack is healthy, start the simulator:

```bash
./scripts/demo/start_demo_simulator.sh
```

Then open the Live page:

```text
https://localhost:6443/live
```

The simulator writes live production data into the isolated demo database. You can use it to present:

- live cockpit
- production run tracking
- measurement events
- visual defect events
- packaging events
- alerts
- OEE and analytics pages
- AI Advisor monitoring/recommendation flow
- audit log and session security pages

## Stop the demo without deleting data

```bash
./scripts/demo/demo_down.sh
```

## Reset the demo completely

This deletes only demo volumes and rebuilds a fresh demo.

```bash
./scripts/demo/demo_reset.sh
```

## Check status

```bash
./scripts/demo/demo_status.sh
```

## Demo vs production

This demo is production-like in topology: separate database, Redis, one-shot migration job, API service, worker service, frontend static hosting, and HTTPS reverse proxy.

It is not a certified production deployment because it uses demo credentials and local self-signed TLS by default. For a real customer pilot, replace the demo secrets, use a real DNS name/certificate, configure customer OIDC/SAML, run the release pipeline, and complete the DBA/security sign-offs.

## Local Ollama / LLM defaults

The demo `.env.demo` file is already configured for local Ollama using the small laptop-friendly model:

```env
AIADVISOR__EXPLANATIONLLMENABLED=true
AIADVISOR__EXPLANATIONLLMMODE=LocalOpenAiCompatible
AIADVISOR__EXPLANATIONLLMREQUIREJSONSCHEMAOUTPUT=true
AIADVISOR__EXPLANATIONLLMFALLBACKTODETERMINISTIC=true

ADVISOR__EXPLANATIONLLMENABLED=true
ADVISOR__EXPLANATIONLLMMODE=LocalOpenAiCompatible
ADVISOR__EXPLANATIONLLMREQUIREJSONSCHEMAOUTPUT=true
ADVISOR__EXPLANATIONLLMFALLBACKTODETERMINISTIC=true

LLM__PROVIDER=OpenAICompatible
LLM__BASEURL=http://host.docker.internal:11434/v1
LLM__MODEL=gemma3:270m
LLM__APIKEY=demo-local-not-used
LLM__TEMPERATURE=0.1
LLM__MAXTOKENS=500
```

Because the backend service runs inside Docker, `LLM__BASEURL` must point to `host.docker.internal`. Do not use `localhost` for Docker-based demo runs; inside the container, `localhost` means the container itself.

Check Ollama on the Windows host before running the demo:

```powershell
ollama list
curl.exe http://localhost:11434/api/tags
```

Check Docker-to-Ollama connectivity after the backend is running:

```powershell
docker compose -p bakery_demo -f docker-compose.demo.yml exec backend curl http://host.docker.internal:11434/api/tags
```

# API host

The API project is the transport layer. It maps HTTP requests to Application contracts and composes Infrastructure adapters.

Current endpoints:

- `GET /` — service identity for local smoke checks.
- `GET /health/live` — process liveness only.
- `POST /api/v1/servers/register` — bootstrap-authenticated server registration.
- `POST /api/v1/servers/{serverId}/heartbeat` — per-process-token-authenticated heartbeat.

The registration bootstrap key is configured through `ServerRegistry:BootstrapKey`, normally as the `ServerRegistry__BootstrapKey` environment variable. Never commit secrets. The current shared-secret bootstrap is for local development only; production requires TLS and a stronger workload identity process.

See `docs/architecture/SERVER_REGISTRY_DESIGN.md` for the current contract, lifecycle rules and limitations.

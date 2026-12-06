# DUNE Server Registry — Design v0.4

**Status:** Local PostgreSQL-backed implementation with separate health/lifecycle state, stale recovery, and `WebApplicationFactory<Program>` + PostgreSQL Testcontainers HTTP contract verification (`ADR-0005`). Production identity, registration idempotency, and lease/fencing design remain open/proposed.

## Purpose and boundaries

The Server Registry is the control plane's inventory of dedicated-server process instances. It records workload type, build, logical region, declared capabilities, capacity, readiness, health and last heartbeat. It will become an input to future allocation and routing, but this version does not route players or expose an administrative server-list endpoint.

- **Unreal dedicated server:** authoritative simulation for its active world instance; will later report process health, readiness and player occupancy.
- **Backend Server Registry:** assigns process-instance IDs, authenticates heartbeats, persists registration state and detects stale processes.
- **PostgreSQL:** durable source of truth for registry records and token hashes.
- **Operations/dashboard:** no server-list or administrative endpoint is exposed yet; those require separate authentication and authorization.

## Storage and technology

- PostgreSQL 18.7 is the local development baseline, using the supported PostgreSQL 18 major release line.
- Npgsql 10.0.4 provides direct ADO.NET access from the .NET 10 backend.
- Storage uses parameterized SQL in the Infrastructure adapter; no ORM is introduced at this stage.
- SQL migration scripts are embedded in the Infrastructure assembly, applied in filename order, tracked in `dune_control.schema_migrations`, and protected by a PostgreSQL advisory lock during startup.
- The API fails startup when PostgreSQL is unavailable or migrations fail. It never silently falls back to in-memory storage.
- `docker-compose.yml` binds PostgreSQL to loopback only and persists database files in a named Docker volume.

## Persisted record

`dune_control.server_processes` stores:

- Backend-assigned `server_id` UUID.
- Workload type, logical region, build version and text-array capabilities.
- Maximum/current player counts.
- SHA-256 hash of the per-process bearer token (never the raw token).
- Lifecycle and health enum values, readiness and stale flags, stale-start and recovery timestamps.
- Registration and last-heartbeat UTC timestamps.

Migration `002_add_server_stale_tracking.sql` adds nullable stale-start and recovery timestamps. Rows already marked stale when it is applied retain a `NULL` `stale_since_utc`, because the original stale-start time cannot be reliably reconstructed. The migration does not invent or backdate timestamps; a later valid heartbeat records recovery, and a subsequent stale period records its timestamp normally.

Database constraints enforce supported enum ranges, maximum capacity, `current_players` bounds, and a 32-byte token hash. Partial indexes support heartbeat-expiry detection and future discovery of healthy/ready processes. Note: `ix_server_processes_stale_heartbeat` currently excludes `Draining` (`6`), whereas the stale-detection query includes `Draining` processes (deferred finding `D4` in `ADR-0005`).

## Registration contract

`POST /api/v1/servers/register`

Authentication: `X-Dune-Bootstrap-Key`, fixed-time comparison (note: length-mismatch short-circuits before `FixedTimeEquals`; deferred finding `D1` in `ADR-0005`). The configured secret must contain at least 32 UTF-8 bytes. Missing/undersized `ServerRegistry:BootstrapKey` returns HTTP 503; a wrong or missing header returns HTTP 401. (By contrast, missing `ConnectionStrings:ServerRegistry` or invalid `HeartbeatIntervalSeconds`/`StaleAfterSeconds` fails API startup with `InvalidOperationException`.)

Request:

```json
{
  "serverType": "PersistentWorld",
  "regionId": "arrakis-local",
  "buildVersion": "dev-0.3",
  "maxPlayers": 40,
  "capabilities": ["movement", "combat", "harvester"]
}
```

The backend assigns a process-instance ID and returns a cryptographically random 256-bit bearer token (URL-safe Base64 encoding of 32 random bytes), setting `Cache-Control: no-store` on the HTTP 200 response. Only its SHA-256 hash is persisted. The token is returned only once at registration. Repeating the same registration request currently creates a new process record and token; see `ADR-0005` for the proposed future idempotency direction. Note: `capabilities` array limits (at most 32 items, each 1–64 non-whitespace characters) are enforced at the HTTP endpoint layer.

## Heartbeat contract

`POST /api/v1/servers/{serverId}/heartbeat`

Route parameter: `{serverId}` must be a 32-character hyphenless `"N"` format non-empty UUID (otherwise HTTP 400).

Authentication: `Authorization: Bearer <per-process-token>`. Missing, malformed, or wrong bearer tokens return HTTP 401; unknown valid-format server IDs return HTTP 404. Note: route/body validation (`400`) and server lookup (`404`) execute before bearer token hash verification (`401`).

Request:

```json
{
  "health": "Healthy",
  "isReady": true,
  "currentPlayers": 3
}
```

The repository locks the server row within a transaction (`FOR UPDATE`), checks the stored token hash using fixed-time comparison in the application, validates capacity and lifecycle, then commits updated health/readiness/occupancy and the UTC heartbeat timestamp. A healthy heartbeat does not override `Draining` or `Quarantined`; `Stopping` and `Stopped` continue to reject heartbeats with HTTP 409 Conflict. Database failures during registration or heartbeat are not currently mapped to a stable API error contract. Under the Production `TestServer` used by integration tests, an unhandled `NpgsqlException` propagates from `HttpClient.SendAsync()`. Production hosting behaviour still requires explicit verification.

## Lifecycle and stale detection

- Health is a process-reported condition; lifecycle is control-plane/operator state. They are stored and updated independently.
- For ordinary lifecycle states, `Healthy` + `isReady=true` -> `Ready`; `Unhealthy` -> `Unhealthy`; `Starting`, `Degraded`, or `isReady=false` -> `Starting`.
- `Draining` and `Quarantined` lifecycle states are preserved across heartbeats; neither state can become player-routable from a healthy report. Stopping and stopped processes reject heartbeats.
- A heartbeat lease expiry marks health `Unhealthy`, sets `is_stale=true`, and records `stale_since_utc` without changing lifecycle. Stopping, stopped and quarantined records are excluded; draining records may become unhealthy/stale but remain draining.
- Stale checks run every five seconds and update a server only on its transition into a stale period, so repeated checks do not reset its timestamp.
- A valid heartbeat clears the stale flag and stale timestamp. Recovery from a stale period records `last_recovered_at_utc`; ordinary heartbeats leave the prior recovery timestamp unchanged.
- Stale and recovery timestamps are UTC. A server is eligible for future routing only when it is Ready, Healthy, ready, not stale and has open player capacity.

This is not yet a routing guarantee; lease/fencing semantics are not implemented.

## Health endpoints

- `GET /health/live` confirms that the API process responds.
- `GET /health/ready` confirms PostgreSQL connectivity.

The API applies outstanding SQL migrations before it starts accepting requests.

## Security posture and limitations

- The shared bootstrap key is for local development only, not production machine identity.
- Per-process bearer tokens have 256 bits of random entropy; only SHA-256 hashes are stored.
- The application verifies token hashes using fixed-time comparison.
- No token rotation/revocation, workload identity, TLS policy, rate limiting, administrative authorization or audit trail exists yet.
- Registration is not idempotent. A lost response may create an unreachable record until it becomes stale. See [ADR-0005](decisions/ADR-0005-server-registry-v04-testing.md) for the proposed future direction (client-generated credentials, idempotency key + payload fingerprint, DB uniqueness, and future workload identity).
- `ServerHealthMonitor` currently catches only `NpgsqlException` (deferred finding `D9` in `ADR-0005`) and `Cache-Control: no-store` is set only on HTTP 200 registration responses (deferred finding `D6`).
- Heartbeat timestamps are durable, but no lease epoch/fencing token prevents stale owners from issuing commands in a future multi-server handoff flow.
- No unauthenticated server enumeration endpoint exists.

## Acceptance checks

1. PostgreSQL is running and the API applies all migrations, including `002_add_server_stale_tracking.sql`.
2. API readiness returns healthy only when PostgreSQL is reachable.
3. Wrong bootstrap key -> HTTP 401.
4. Valid registration -> backend ID and process token; record persisted.
5. Missing/invalid bearer token -> HTTP 401.
6. Valid heartbeat -> expected Ready state and capacity.
7. Player count above registered capacity -> HTTP 400.
8. Restarting the API does not remove the record or token hash; the original process token can still send a heartbeat after restart.
9. A process missing heartbeats becomes unhealthy and stale in durable storage without changing lifecycle; one stale timestamp is retained until a valid heartbeat clears it and records recovery.
10. Restarting the API with database unavailable fails clearly rather than switching to in-memory mode.

## Next architecture steps

1. Design and approve durable server identity and registration idempotency alongside Unreal dedicated-server startup (`ADR-0005`).
2. Agree on lease expiry, ownership epochs and fencing tokens.
3. Address deferred security/operational findings (`D1`, `D4`, `D6`, `D9` in `ADR-0005`).
4. Add authenticated administrative discovery and observability.
5. Introduce server allocation and player session ownership only after registry lease semantics are designed.
6. Connect an Unreal dedicated-server bootstrap/heartbeat client after the backend contract stabilizes.

# ADR-0005: Server Registry v0.4 HTTP Contract Verification and Registration Idempotency Direction

- **Date:** 2026-12-05
- **Decision label:** PROPOSED (implemented on `feature/server-registry-v0.4` for review; not yet formally accepted; future idempotency direction and deferred production fixes remain unapproved proposals)
- **Owner approval:** Pending final review (v0.4 test implementation and documentation completed on feature branch; future idempotency implementation pending Unreal server-startup design)
- **Related documents:** [SERVER_REGISTRY_DESIGN.md](../SERVER_REGISTRY_DESIGN.md), [ADR-0004-postgresql-server-registry-storage.md](ADR-0004-postgresql-server-registry-storage.md), [PROJECT_HANDOFF.md](../../../PROJECT_HANDOFF.md)

*(Note: Numbered `ADR-0005` because `ADR-0004` is already assigned to PostgreSQL persistence for the Server Registry.)*

## Context

Server Registry v0.3 established domain rules (`ServerInstance`), PostgreSQL persistence (`PostgresServerRegistry`), embedded SQL migrations (`PostgresDatabaseInitializer`), background stale tracking (`ServerHealthMonitor`), and ASP.NET Core minimal API routes (`/health/live`, `/health/ready`, `/`, `POST /api/v1/servers/register`, `POST /api/v1/servers/{serverId}/heartbeat`).

However, the existing test suite in `Dune.Backend.Tests` only instantiated `ServerInstance`, `InMemoryServerRegistry`, and `PostgresServerRegistry` directly. It did not exercise the actual HTTP pipeline: ASP.NET Core routing, JSON binding, header authentication, `Cache-Control` headers, status-code mapping, startup fail-fast validation, or health/readiness endpoints under PostgreSQL outage.

In addition, registration is not idempotent: if a server's registration succeeds in PostgreSQL but the HTTP response is lost before reaching the server, a retry creates a second orphaned record and a new token, leaving the first token unrecoverable because only its SHA-256 hash is stored.

## Options considered

### HTTP verification scope

1. **Approach A — Core HTTP verification only:** test registration, heartbeat, and healthy readiness routes, leaving startup failure and database outage unverified.
2. **Approach B — Complete verification in two phases (Selected):** first add `WebApplicationFactory<Program>` HTTP contract tests backed by isolated PostgreSQL 18.7 Testcontainers; second add isolated fail-fast startup and post-startup database-loss tests without altering production API behaviour.
3. **Approach C — Fix production behaviour alongside adding tests:** remediate security, availability, and index findings in the same milestone, which mixes test coverage with contract changes.

## Decision

1. **Verify the real HTTP pipeline with `WebApplicationFactory<Program>` and isolated PostgreSQL 18.7 Testcontainers (`Approach B`):**
   - `Dune.Backend.Tests` references `Dune.Backend.Api` and `Microsoft.AspNetCore.Mvc.Testing`.
   - `ServerRegistryApiFactory` runs in `Production` and injects a Testcontainers PostgreSQL connection string, a test-only bootstrap key, and `ServerRegistry:StaleAfterSeconds = 3600` via `IWebHostBuilder.UseSetting(...)` so the background `ServerHealthMonitor` does not interfere with ordinary HTTP contract tests. Empirically verified to override inherited `ConnectionStrings__ServerRegistry` and `ServerRegistry__BootstrapKey` environment variables without clearing host configuration sources globally (residual limitation: unrelated host keys or future `ServerRegistry:*` keys not explicitly overridden remain inherited).
   - `PostgresApiFixture` verifies both its cleanup `DataSource` and the application's `NpgsqlDataSource` from `Factory.Services` against the Testcontainers target (connection parameters and live `current_database()`, `current_user`, `inet_server_port()`) before executing `TRUNCATE TABLE dune_control.server_processes;`, preserving `dune_control.schema_migrations`. Tests never read `backend/.env` or touch the local development database, and never silently skip when Docker is unavailable.
   - Isolated tests (`FailFastStartupTests`, `ReadinessLossTests`, `DatabaseSafetyGuardTests`) verify fail-fast startup when PostgreSQL is missing/unreachable or timing options are invalid, verify `/health/live` (`200`) vs `/health/ready` (`503`) and unsuccessful or `NpgsqlException`-propagating registry calls under `Production` `TestServer` when PostgreSQL stops after startup, and verify that mismatched DB connections abort before truncation.
2. **Preserve existing v0.3 production behaviour during v0.4:** no production code, HTTP contracts, authentication rules, or database schemas are altered in v0.4.

## Deferred production findings

The following observations from the v0.4 investigation are intentionally deferred and **must not** be silently changed as part of test work:

| Reference | Finding | Status |
|---|---|---|
| D1 | `FixedTimeSecretEquals` in `ServerRegistryEndpoints` short-circuits on UTF-8 byte-length mismatch before `CryptographicOperations.FixedTimeEquals`. | **DEFERRED** — record for separate security hardening (e.g., compare fixed-length SHA-256 digests). |
| D4 | Partial index `ix_server_processes_stale_heartbeat` excludes `Draining` (`lifecycle_state NOT IN (6, 7, 8, 10)`), whereas `PostgresServerRegistry.MarkStaleServersAsync` only excludes `Stopping`, `Stopped`, and `Quarantined` (`7, 8, 10`). | **DEFERRED** — document; evaluate index alignment in a later migration. |
| D6 | `Cache-Control: no-store` is set on successful `200 OK` registration responses, not consistently on registration error responses. | **DEFERRED** |
| D9 | `ServerHealthMonitor` catches only `NpgsqlException`; other transient exceptions could stop the background service/host. | **DEFERRED** |
| D10 | `ServerHealthMonitor` runs on a 5-second `PeriodicTimer` during `WebApplicationFactory` hosts. | Mitigated in v0.4 tests via `ServerRegistry:StaleAfterSeconds = 3600`. |

Additional observed contract details verified as-is in v0.4:
- `{serverId}` in `POST /api/v1/servers/{serverId}/heartbeat` strictly requires a 32-character hyphenless `"N"` UUID (`400` otherwise).
- Heartbeat route validation (`400`) and unknown-server lookup (`404`) execute before bearer token hash verification (`401`).
- Unhandled `NpgsqlException` in `/register` or `/heartbeat` has no exception-handling middleware in `Program.cs` (in `Production`, `TestServer` propagates `NpgsqlException` directly from `HttpClient.SendAsync()` instead of returning `503` ProblemDetails or `500`).

## Proposed registration reliability and idempotency direction

**Status:** **PROPOSED** (not implemented in v0.4; requires joint design with Unreal dedicated-server startup and credential persistence before implementation).

To eliminate abandoned registrations caused by lost registration responses **without** storing plaintext or recoverable server credentials in PostgreSQL:

1. A dedicated server generates its own cryptographically random credential locally before calling registration.
2. The server retains that credential securely in memory/local process state across registration retries.
3. The backend stores only the SHA-256 hash of the presented credential (never the raw secret).
4. Registration requests carry a client-supplied idempotency key and are fingerprinted with a canonical payload hash (`serverType`, `regionId`, `buildVersion`, `maxPlayers`, canonicalized `capabilities`).
5. Retrying with the same idempotency key and matching payload fingerprint returns the original `serverId` and registration metadata without creating a duplicate process row.
6. Reusing the same idempotency key with a different payload fingerprint returns `409 Conflict`.
7. PostgreSQL uniqueness constraints enforce single creation under concurrent duplicate requests.
8. Workload identity (e.g., per-host/orchestrator credentials over TLS) will eventually replace the shared local development bootstrap key.

## Consequences

- Automated tests now verify the full ASP.NET Core HTTP pipeline, headers, serialization, concurrency, startup guards, and database-loss readiness behaviour against real PostgreSQL 18.7 containers.
- Running the full test suite requires Docker Desktop / a working Docker daemon.
- Future implementation of registration idempotency will require an approved API contract change (accepting client-generated credentials or asymmetric proof-of-possession plus `Idempotency-Key` headers) and an additive database migration.

## Revisit when

- Implementing registration idempotency alongside Unreal dedicated-server bootstrap.
- Hardening authentication, error responses, `ServerHealthMonitor`, or stale-heartbeat indexing in a dedicated backend milestone.

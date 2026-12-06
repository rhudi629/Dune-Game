# DUNE Backend

Initial backend implementation for the DUNE project. This remains a **modular monolith**: one ASP.NET Core API host with Domain, Application and Infrastructure boundaries.

## Current status

- Target framework: .NET 10 (`net10.0`).
- API host: ASP.NET Core minimal API.
- Server Registry: authenticated process registration and heartbeats.
- Registry persistence: PostgreSQL using Npgsql 10.0.4.
- Schema management: ordered embedded SQL migrations applied before the API starts.
- Development database: PostgreSQL 18.7 in Docker Compose, bound to localhost only.
- Access tokens: raw 256-bit random process token returned at registration; only its SHA-256 hash is stored in PostgreSQL.
- Health endpoints: `/health/live` for API liveness and `/health/ready` for PostgreSQL readiness.
- Not implemented: durable machine identity, registration idempotency, token rotation/revocation, administrative discovery, player sessions, region allocation, Redis, event broker or production deployment automation.

## Requirements

- .NET 10 SDK.
- Docker Desktop with Docker Compose v2 for the local PostgreSQL container.

## 1. Configure local PostgreSQL

Run these commands from the repository root (`D:\DUNE GAME`):

```powershell
Set-Location "D:\DUNE GAME"
.\scripts\Initialize-LocalDatabase.ps1
```

The helper creates a `backend/.env` file with a cryptographically random database password when one does not already exist, then starts PostgreSQL. The `backend/.env` file is ignored by Git. The database listens only on `127.0.0.1:5432`.

Useful database commands:

```powershell
docker compose ps
docker compose logs postgres
docker compose down
```

`docker compose down` stops and removes the container but keeps the named database volume. Do **not** use `docker compose down -v` unless you intentionally want to delete the local database and all persisted registry records.

## 2. Build the backend

```powershell
Set-Location "D:\DUNE GAME\backend"
dotnet restore .\Dune.Backend.sln
dotnet build .\Dune.Backend.sln --no-restore
```

## 3. Configure and run the API

In the PowerShell window that will run the API, load the database password from the `backend/.env` file into the environment and configure the connection string:

```powershell
Set-Location "D:\DUNE GAME"
$dbLine = Get-Content .\backend\.env | Where-Object { $_ -match '^POSTGRES_PASSWORD=' } | Select-Object -First 1
$dbPassword = $dbLine.Substring('POSTGRES_PASSWORD='.Length)
$env:ConnectionStrings__ServerRegistry = "Host=localhost;Port=5432;Database=dune_backend;Username=dune_backend;Password=$dbPassword"

$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$secretBytes = New-Object byte[] 32
$rng.GetBytes($secretBytes)
$rng.Dispose()
$env:ServerRegistry__BootstrapKey = [Convert]::ToBase64String($secretBytes)
Write-Host "Copy this temporary bootstrap key into the test-client PowerShell window:" $env:ServerRegistry__BootstrapKey

Set-Location "D:\DUNE GAME\backend"
dotnet run --project .\src\Dune.Backend.Api\Dune.Backend.Api.csproj
```

On startup, the API connects to PostgreSQL and applies any unapplied SQL migrations. It fails to start if the database connection or migration fails; it never silently falls back to volatile in-memory storage. The launch profile uses `http://localhost:5080`.

Use a new temporary bootstrap key for each local API session. Do not commit it or send it in chat. Do not use this shared bootstrap secret over an untrusted network. Production registration must use a hardened machine/workload identity flow over TLS.

## 4. Run the Server Registry smoke tests

In a second PowerShell window:

```powershell
Set-Location "D:\DUNE GAME"
$env:ServerRegistry__BootstrapKey = 'PASTE-TEMPORARY-KEY-HERE'
.\scripts\Test-ServerRegistry.ps1
```

The script checks PostgreSQL readiness, rejection of a wrong bootstrap key, server registration, rejection of missing per-process authentication, a valid healthy/ready heartbeat, and player-capacity validation. At the end it writes a temporary test token to your Windows temp directory so the next step can verify persistence.

## 5. Verify persistence across an API restart

1. Stop the API window with `Ctrl+C` (leave the PostgreSQL container running).
2. Start the API again using the same commands and a newly generated bootstrap key.
3. In the test PowerShell window, update `$env:ServerRegistry__BootstrapKey` to the new bootstrap key.
4. Run:

```powershell
.\scripts\Test-ServerRegistry.ps1 -Phase VerifyPersistence
```

The test sends a heartbeat using the original server ID and original process token. Success proves the server record and token hash survived the API restart. The API restart does not restart or clear PostgreSQL. The test removes its temporary credential file after successful verification.

## Configuration

| Setting | Source | Meaning |
|---|---|---|
| `ConnectionStrings:ServerRegistry` | `ConnectionStrings__ServerRegistry` environment variable | PostgreSQL connection string; required |
| `ServerRegistry:HeartbeatIntervalSeconds` | appsettings / environment configuration | Expected server heartbeat interval; default 15, allowed 5-120 seconds |
| `ServerRegistry:StaleAfterSeconds` | appsettings / environment configuration | Time without a heartbeat before the server becomes Unhealthy; default 45 and at least twice heartbeat interval |
| `ServerRegistry:BootstrapKey` | `ServerRegistry__BootstrapKey` environment variable | Local bootstrap secret; minimum 32 UTF-8 bytes |

## Database layout

Migration `001_create_server_processes.sql` creates schema `dune_control` and table `dune_control.server_processes`. Migration `002_add_server_stale_tracking.sql` adds nullable `stale_since_utc` and `last_recovered_at_utc` timestamps. Health is independent of control-plane lifecycle: missed heartbeats mark health unhealthy and record the start of one stale period without overwriting lifecycle. A valid heartbeat clears stale state and records recovery when applicable. PostgreSQL constraints enforce valid enum values, player capacity and token-hash size. Partial indexes support stale-heartbeat detection and future routable-server discovery.

Rows that were already marked stale when migration 002 is applied retain `NULL` in `stale_since_utc`: their original stale-start time cannot be reliably reconstructed. Migration 002 does not invent or backdate timestamps. A valid heartbeat recovery records `last_recovered_at_utc`; if that server later becomes stale again, the new stale period records `stale_since_utc` normally.

Applied migration versions are recorded in `dune_control.schema_migrations`. SQL migration files are embedded in the Infrastructure assembly and run in filename order under a PostgreSQL advisory lock.

## Automated tests

The backend test project runs domain unit tests, PostgreSQL repository integration tests, and full ASP.NET Core HTTP integration tests (`WebApplicationFactory<Program>`) using isolated PostgreSQL 18.7 Testcontainers containers (including isolated startup-failure and database-outage readiness tests). Docker Desktop must be available. Tests never read `backend/.env` or touch the local persistent database. Run from `backend`:

```powershell
dotnet restore .\Dune.Backend.sln
dotnet build .\Dune.Backend.sln --no-restore
dotnet test .\Dune.Backend.sln --no-build
```

See [tests/README.md](tests/README.md) and [ADR-0005](../docs/architecture/decisions/ADR-0005-server-registry-v04-testing.md) for test coverage and deferred findings.

## Endpoints

| Method | Path | Authentication | Purpose |
|---|---|---|---|
| `GET` | `/health/live` | None | API process liveness |
| `GET` | `/health/ready` | None | PostgreSQL dependency readiness |
| `POST` | `/api/v1/servers/register` | `X-Dune-Bootstrap-Key` | Register a process and issue its bearer token |
| `POST` | `/api/v1/servers/{serverId}/heartbeat` | `Authorization: Bearer <token>` | Persist health, readiness and player counts |

There is intentionally no unauthenticated endpoint to enumerate servers. Administrative discovery will receive a separate authentication and authorization design.

## Current limitations and next decisions

- Registration creates a new process-instance ID on every request. There is not yet an idempotency key, so a lost registration response can leave an unused record until it becomes stale. See [ADR-0005](../docs/architecture/decisions/ADR-0005-server-registry-v04-testing.md) for the proposed future idempotency direction and deferred v0.4 findings.
- The shared bootstrap key is for local development only. Production should use workload identity, credential rotation/revocation, TLS, rate limits and audit trails.
- Heartbeat timestamps are durable, but a formal lease/fencing-token protocol is not implemented yet. A stale server can recover by sending a valid heartbeat; production routing must use ownership epochs/leases before handoffs are trusted.
- No server-list/admin API or player-routing endpoint is exposed yet.
- Do not delete the PostgreSQL volume during normal development. It contains the persistent registry records.

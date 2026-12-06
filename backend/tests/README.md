# Backend tests

`Dune.Backend.Tests` contains domain unit tests, in-memory tests, PostgreSQL repository integration tests, and ASP.NET Core HTTP API integration tests using `WebApplicationFactory<Program>`.

All PostgreSQL-backed tests start isolated PostgreSQL 18.7 containers through Testcontainers and apply the same embedded SQL migrations (`001_create_server_processes.sql`, `002_add_server_stale_tracking.sql`) as the API. Docker Desktop must be running; tests do not fall back to or silently skip when Docker is unavailable, and never connect to the developer's local database (`localhost:5432`) or read `backend/.env`.

## Test suites

- `ServerInstanceTests.cs` — domain state transitions, capacity bounds, and stale/recovery rules.
- `InMemoryServerRegistryTests.cs` — test-only in-memory adapter sanity coverage.
- `PostgresServerRegistryTests.cs` — repository-level PostgreSQL integration tests against an isolated Testcontainer.
- `Api/PostgresApiFixture.cs` & `Api/ServerRegistryApiFactory.cs` — shared `WebApplicationFactory<Program>` (`Production` environment) and isolated PostgreSQL 18.7 test fixture (`ServerRegistry:StaleAfterSeconds = 3600`, test-only bootstrap key, `TRUNCATE` cleanup between tests while preserving `dune_control.schema_migrations`). Before any `TRUNCATE`, the fixture verifies that both its cleanup `DataSource` and the application's resolved `NpgsqlDataSource` from `Factory.Services` match the Testcontainers connection and live PostgreSQL identity (`current_database()`, `current_user`, `inet_server_port()`).
- `Api/DatabaseSafetyGuardTests.cs` — verifies that mismatched application or fixture database targets abort before any `TRUNCATE` executes.
- `Api/HealthEndpointTests.cs` — HTTP verification for `/health/live`, `/health/ready`, and `/`.
- `Api/ServerRegistryRegistrationApiTests.cs` — HTTP verification for `POST /api/v1/servers/register` (auth, `503` unconfigured key, validation, `Cache-Control: no-store`, 32-byte token decoding, SHA-256 hash-only storage, and current non-idempotent repeat behavior).
- `Api/ServerRegistryHeartbeatApiTests.cs` — HTTP verification for `POST /api/v1/servers/{serverId}/heartbeat` (route ID validation, bearer auth, `404` unknown server, capacity/lifecycle checks, `Draining`/`Quarantined` preservation, `Stopping`/`Stopped` `409` conflict, stale recovery, and concurrent heartbeats).
- `Api/FailFastStartupTests.cs` — isolated startup failure verification when connection strings, timing options, or database connectivity are invalid.
- `Api/ReadinessLossTests.cs` — isolated post-startup database outage verification (`/health/live` stays `200`, `/health/ready` returns `503`, and registration/heartbeat fail or propagate unhandled `NpgsqlException` under `Production` `TestServer`).

### Configuration isolation note

`ServerRegistryApiFactory` uses `IWebHostBuilder.UseSetting(...)` (which takes precedence over `ConnectionStrings__ServerRegistry` and `ServerRegistry__BootstrapKey` environment variables) and runs in `Production` (avoiding `appsettings.Development.json` and User Secrets). It intentionally does not wipe ASP.NET Core configuration providers globally; unrelated host settings or future `ServerRegistry:*` keys not explicitly overridden by `UseSetting` remain inherited from the process environment.

Run the backend checks from `backend`:

```powershell
dotnet restore .\Dune.Backend.sln
dotnet build .\Dune.Backend.sln --no-restore
dotnet test .\Dune.Backend.sln --no-build
```

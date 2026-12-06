# DUNE — Backend Software Structure

**Document ID:** DUNE-ARCH-002\
**Version:** 0.2 — Updated for Server Registry v0.4 baseline\
**Date:** 5 December 2026\
**Status:** Active for Server Registry v0.3/v0.4 (`ADR-0004`, `ADR-0005`); downstream modules remain proposed/deferred\
**Related:** `MASTER_SERVER_ARCHITECTURE_BLUEPRINT.md` (DUNE-ARCH-001), `SERVER_REGISTRY_DESIGN.md`

## 1. Purpose

This document turns the master-server blueprint into a practical source-code structure. It defines project boundaries, dependency direction, module ownership and the order in which the backend should grow.

The structure is intentionally small. It should make the first server-registration and heartbeat capability straightforward without committing the project to a distributed microservice deployment too early.

## 2. Architecture style

**Proposed: modular monolith.** Start with one ASP.NET Core API deployment and four .NET projects. Keep domain modules separated in code. Split a module into another process only when measured scale, isolation, deployment frequency or availability requirements justify it.

This avoids two opposite risks:

- A single unstructured API where business rules, HTTP code and database access become tangled.
- A premature microservice system that requires service discovery, network contracts, deployment automation and observability before the first multiplayer slice exists.

The master server is a logical control plane. It is not one process responsible for every gameplay tick. Unreal dedicated servers remain authoritative for active real-time simulation.

## 3. Repository layout

```text
DUNE GAME/
├── docs/
│   └── architecture/
│       ├── MASTER_SERVER_ARCHITECTURE_BLUEPRINT.md
│       ├── SOFTWARE_STRUCTURE.md
│       └── decisions/
│           └── ADR-0003-backend-modular-monolith.md
├── game/
│   └── DUNEgame/                 # Existing Unreal Engine project; do not move
└── backend/
    ├── Dune.Backend.sln
    ├── Directory.Build.props
    ├── README.md
    ├── .gitignore
    ├── src/
    │   ├── Dune.Backend.Api/
    │   │   ├── Modules/
    │   │   │   └── ServerRegistry/   # HTTP endpoints, options, health monitor
    │   │   └── Program.cs
    │   ├── Dune.Backend.Application/
    │   │   └── Modules/
    │   │       └── ServerRegistry/
    │   ├── Dune.Backend.Domain/
    │   │   └── Modules/
    │   │       └── ServerRegistry/
    │   └── Dune.Backend.Infrastructure/
    │       ├── Database/             # Initializer and embedded SQL migrations
    │       └── Modules/
    │           └── ServerRegistry/
    └── tests/
        ├── README.md
        └── Dune.Backend.Tests/       # Domain, Postgres repository, and WebApplicationFactory HTTP tests
```

The initial scaffold creates the four projects and the first small Server Registry domain vocabulary. Additional modules are added when a real use case needs them, not as empty projects pre-emptively.

## 4. Project responsibilities

| Project | Owns | Must not own |
|---|---|---|
| `Dune.Backend.Domain` | Entities, value objects, invariants and domain events | HTTP, SQL, Redis, Unreal networking or hosting SDKs |
| `Dune.Backend.Application` | Use cases, orchestration, validation policies and ports/interfaces | HTTP transport details or concrete database clients |
| `Dune.Backend.Infrastructure` | Persistence, cache, messaging, process/hosting adapters | Game rules or API route definitions |
| `Dune.Backend.Api` | HTTP routes, authentication middleware, transport DTOs, dependency composition | Durable business rules or direct table manipulation |

Dependency direction:

```text
Dune.Backend.Api ───────────────┐
       │                        │
       ▼                        ▼
Application ◄──────────── Infrastructure
       │                        ▲
       ▼                        │
     Domain ◄───────────────────┘
```

More precisely: Application references Domain; Infrastructure references Application and Domain; API references Application and Infrastructure. Domain references nothing in this solution.

## 5. Initial backend modules

The following are logical modules, not separate deployables:

1. **Server Registry (first):** server process identity, type, build, endpoint, lifecycle state, heartbeat and health observations.
2. **Universe Directory (later):** logical region identity, region-to-server assignment and lease/fencing information.
3. **Session and Routing (later):** account/character eligibility, session ownership and short-lived connection tickets.
4. **Server Lifecycle (later):** launch, readiness, drain, stop, quarantine and replacement through a hosting adapter.
5. **Operations and Audit (later):** authenticated administrative queries/actions and immutable audit history.
6. **Identity and Characters (Stage 1 integration):** player account and character access required for the first multiplayer persistence slice.
7. **Inventory, Economy, Organisations and World Simulation (later):** separate data ownership and use cases when those gameplay systems are ready.

Do not implement all these modules now. The first coding milestone is Server Registry.

## 6. First implementation sequence

### 6.1 Server Registry (Implemented v0.3 / Verified v0.4)

Implemented in the current repository:

1. Domain model (`ServerInstance`, `ServerSnapshot`, `ServerId`, `ServerType`, `ServerHealthStatus`, `ServerLifecycleState`).
2. Application ports and contracts (`IServerRegistry` with `RegisterAsync`, `RecordHeartbeatAsync`, `MarkStaleServersAsync`; list/query administrative endpoints are deferred).
3. In-memory test adapter (`InMemoryServerRegistry`) and durable PostgreSQL adapter (`PostgresServerRegistry` with `Npgsql 10.0.4` and ordered embedded SQL migrations in `PostgresDatabaseInitializer`).
4. Authenticated minimal API routes under `/api/v1/servers` (`POST /register` and `POST /{serverId}/heartbeat`) and background stale monitoring (`ServerHealthMonitor`).
5. Domain, PostgreSQL repository, and `WebApplicationFactory<Program>` HTTP integration tests backed by isolated PostgreSQL 18.7 Testcontainers (`Dune.Backend.Tests`).

### 6.2 Readiness and persistence

The API exposes both `/health/live` (process liveness) and `/health/ready` (PostgreSQL `SELECT 1` readiness check). On startup, `Program.cs` runs `PostgresDatabaseInitializer.InitializeAsync()` before accepting HTTP traffic and fails startup if PostgreSQL is unreachable or migrations fail. Redis and NATS JetStream remain deferred candidates, not active dependencies.

## 7. Current and proposed technology baseline

| Area | Position | Status |
|---|---|---|
| Backend language/runtime | C# on .NET 10 (`net10.0`) | Implemented baseline |
| HTTP host | ASP.NET Core minimal API | Implemented baseline |
| Backend shape | Modular monolith | Implemented baseline (`ADR-0003`) |
| Durable database | PostgreSQL 18.7 via Npgsql 10.0.4 + embedded SQL migrations | Implemented for Server Registry (`ADR-0004`) |
| Automated API & DB tests | xUnit + `WebApplicationFactory<Program>` + Testcontainers (`postgres:18.7`) | Implemented (`ADR-0005`) |
| Cache | Redis | Deferred until a measured use case exists |
| Messaging | NATS JetStream | Deferred until asynchronous domain events are required |
| Hosting | Provider-neutral adapter boundary | Open |
| Dashboard | Separate future React + TypeScript application | Deferred |

.NET 10 is selected for the initial scaffold because it is the active LTS release. Revisit the target framework during planned dependency/runtime maintenance, not as an incidental change. Do not confuse the .NET runtime target with the Unreal Engine version.

## 8. Security boundaries

- Public game clients must not register or heartbeat server processes.
- Dedicated servers must authenticate as trusted server processes.
- Player and server credentials must be short-lived and scoped.
- Admin operations must use a separate authenticated/authorized path and produce audit records.
- Health endpoints must expose no secrets, internal addresses or sensitive diagnostics.
- Database credentials and signing keys must come from local secret storage or deployment secret management, never committed files.
- Do not create registration/admin endpoints before their authn/authz contracts are designed.

## 9. Build and verification

From PowerShell:

```powershell
Set-Location "D:\DUNE GAME\backend"
dotnet restore .\Dune.Backend.sln
dotnet build .\Dune.Backend.sln --no-restore
dotnet test .\Dune.Backend.sln --no-build
```

Running the API against local PostgreSQL requires Docker Desktop and the setup steps in [backend/README.md](../../backend/README.md). Running `dotnet test` uses isolated Testcontainers PostgreSQL 18.7 containers and also requires Docker Desktop.

## 10. Explicitly not decided yet

- Production server credential/workload identity, registration idempotency (`ADR-0005`), rotation and revocation.
- Server ID lifetime across process restarts.
- Production heartbeat cadence and stale-server thresholds.
- Public/private endpoint representation and NAT traversal strategy.
- Server build compatibility rules.
- Region lease storage, epoch generation and failure recovery.
- Event broker adoption and event contracts.
- Hosting provider and process allocator.
- Whether/when API and background workers become separate deployables.

These must remain visible design questions until the relevant implementation requires an answer.

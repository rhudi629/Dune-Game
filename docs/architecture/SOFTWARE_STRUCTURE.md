# DUNE — Backend Software Structure

**Document ID:** DUNE-ARCH-002  
**Version:** 0.1 — Initial scaffold proposal  
**Date:** 3 December 2026  
**Status:** Proposed; review before adding persistence or public control endpoints  
**Related:** `MASTER_SERVER_ARCHITECTURE_BLUEPRINT.md` (DUNE-ARCH-001)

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
    │   │   ├── Endpoints/        # HTTP route mapping; keep thin
    │   │   └── Program.cs
    │   ├── Dune.Backend.Application/
    │   │   └── Modules/
    │   │       └── ServerRegistry/
    │   ├── Dune.Backend.Domain/
    │   │   └── Modules/
    │   │       └── ServerRegistry/
    │   └── Dune.Backend.Infrastructure/
    │       └── Modules/
    │           └── ServerRegistry/
    └── tests/
        └── README.md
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

### 6.1 Server Registry

1. Agree the registration request/response contract and trusted-server authentication mechanism.
2. Define `ServerRecord` and lifecycle transitions in Domain.
3. Define Application use cases: register, heartbeat, list/query and mark stale.
4. Add an in-memory adapter for repeatable tests and a local prototype.
5. Add API routes under `/api/v1/servers` only after authentication and validation are included.
6. Add unit and integration tests.
7. Replace the in-memory adapter with PostgreSQL persistence after the schema and concurrency rules are agreed.

### 6.2 Readiness and persistence

The scaffold exposes only `/health/live`. Add `/health/ready` when the API has real dependencies and can report whether it is safe to receive traffic. A live process can still be unready if its database or required configuration is unavailable.

PostgreSQL is the proposed durable store in the master blueprint, but the database schema, ORM choice, migration strategy and connection management are not part of this first scaffold. Redis and NATS JetStream remain optional candidates, not prerequisites.

## 7. Initial technology baseline

| Area | Initial position | Status |
|---|---|---|
| Backend language/runtime | C# on .NET 10 | Proposed baseline |
| HTTP host | ASP.NET Core minimal API | Proposed baseline |
| Backend shape | Modular monolith | Proposed baseline |
| Durable database | PostgreSQL | Proposed in master blueprint; not added to code yet |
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
Set-Location D:\DUNE GAME\backend
dotnet restore .\Dune.Backend.sln
dotnet build .\Dune.Backend.sln --no-restore
dotnet run --project .\src\Dune.Backend.Api\Dune.Backend.Api.csproj
```

Then from another PowerShell window:

```powershell
Invoke-RestMethod http://localhost:5080/health/live
```

The first verification gate is a clean restore/build and a successful liveness response. It is not a test of database persistence, authentication, dedicated-server connectivity or production readiness.

## 10. Explicitly not decided yet

- Registration credential type, rotation and revocation.
- Server ID lifetime across process restarts.
- Heartbeat cadence and stale-server thresholds.
- Public/private endpoint representation and NAT traversal strategy.
- Server build compatibility rules.
- Region lease storage, epoch generation and failure recovery.
- PostgreSQL access library/ORM and schema/migration approach.
- Event broker adoption and event contracts.
- Hosting provider and process allocator.
- Whether/when API and background workers become separate deployables.

These must remain visible design questions until the relevant implementation requires an answer.

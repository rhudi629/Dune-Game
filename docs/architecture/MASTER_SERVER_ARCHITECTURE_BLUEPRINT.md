# DUNE — Master Server & Persistent Universe Architecture Blueprint

**Document ID:** DUNE-ARCH-001  
**Version:** 0.1 — Draft for owner review  
**Date:** 3 December 2026  
**Status:** Proposed technical architecture; not yet approved as an implementation contract  
**Project engine:** Unreal Engine 5.8.4 (current project baseline)  
**Repository:** `rhudi629/Dune-Game`  
**Intended location:** `docs/architecture/MASTER_SERVER_ARCHITECTURE_BLUEPRINT.md`

---

## 1. Purpose

This document establishes the first coherent technical blueprint for the DUNE master server and the systems around it. It explains how one persistent universe can be operated by multiple Unreal Engine dedicated-server processes, backend services, databases and operational tools.

It is a design document, not a claim that all of these systems already exist. The current Unreal project is a C++ Third Person template; a production-capable dedicated-server target, server deployment process, region leasing/handoff, player sessions, and persistent-world simulation have not yet been implemented. As of Server Registry v0.4, an initial ASP.NET Core / PostgreSQL 18.7 Server Registry slice (`POST /api/v1/servers/register`, `POST /api/v1/servers/{serverId}/heartbeat`, `/health/live`, `/health/ready`, stale detection, and HTTP/Testcontainers integration tests) is implemented in `backend/` (see [SERVER_REGISTRY_DESIGN.md](SERVER_REGISTRY_DESIGN.md) and [ADR-0005](decisions/ADR-0005-server-registry-v04-testing.md)).

The blueprint is intended to:

- Translate the game vision into technical requirements.
- Define the responsibilities and boundaries of the master/control plane, gameplay servers, backend domains and persistence layer.
- Establish safe rules for server ownership, player sessions, region handoffs, durable data and recovery.
- Recommend a practical initial technology direction without prematurely locking the hosting provider or introducing unnecessary infrastructure.
- Give ChatGPT, Claude, GitHub Copilot and future collaborators one shared architecture reference.
- Break implementation into small prototypes with measurable acceptance criteria.

The repository remains the source of truth. A chat discussion does not approve a design change; important decisions must be reflected in this document or a recorded Architecture Decision Record (ADR).

## 2. Source material and design intent

This blueprint is based first on the project owner's source documents:

1. **`Dune Game Design Document.docx`**, dated 30 November 2026.
2. **`PROJECT_HANDOFF.md`**, dated 1 December 2026.

The following game requirements are treated as design inputs:

- The preferred player experience is **one persistent universe that continues to exist** rather than disconnected seasonal worlds.
- Arrakis is the initial world focus. Other planets may be added over time.
- Players create Houses and clans; game-run factions should also support players who prefer independent or solo play.
- Spice, territory, organisations, the economy and political power are important parts of the persistent world.
- The world should continue to change when individual players log off.
- Official duels use separate servers, with spectators as part of the intended experience.
- A deliberately small first playable slice is preferred: one harvester, one sandworm and a few players/friends.
- Seasons remain a possible alternative, not the current preferred direction.

The original design document uses the phrase “a single huge server”. This blueprint preserves the intended *single connected persistent universe*, but does not interpret that phrase as a requirement to run the entire universe inside one Unreal process or on one physical machine. The existing handoff already recommends a logically unified universe distributed across authoritative gameplay servers and backend services.

### 2.1 Decision-status vocabulary

| Label | Meaning | Treatment |
|---|---|---|
| **DECIDED** | Explicitly chosen by the project owner | Preserve unless the owner changes it |
| **PREFERRED** | Current owner preference, but not irrevocably locked | Design around it while retaining reasonable options |
| **PROPOSED** | Technical recommendation in this blueprint | Validate and obtain owner approval before implementation becomes dependent on it |
| **IDEA** | An idea from the game design document | Do not silently turn it into a requirement |
| **OPEN** | An unresolved product or technical question | Keep visible; do not guess |
| **DEFERRED** | Deliberately postponed | Revisit when the relevant milestone needs it |

### 2.2 Current owner constraints and preferences

| Topic | Current position |
|---|---|
| Overall architecture approach | **DECIDED: Hybrid** — interpreted here as active real-time gameplay simulation in Unreal dedicated servers, combined with backend services/workers for persistent records and off-screen/time-based world simulation. This interpretation should be confirmed as the design is reviewed. |
| World model | **PREFERRED: One persistent connected universe** |
| Official duels | **DECIDED: Separate servers** |
| Hosting provider | **OPEN: Not selected** |
| Initial infrastructure budget | **FLEXIBLE:** no fixed cap supplied for the architecture exercise |
| First world | **PREFERRED: Arrakis first** |
| First playable slice | **PREFERRED: One harvester, one sandworm, a few players** |
| Seasons | **OPEN / ALTERNATIVE:** not the current preferred model |

## 3. Executive architecture recommendation

### 3.1 The central idea

Build a **logically unified persistent universe** from three cooperating planes:

1. **Control plane** — the master server system. It knows which game-server processes exist, which world regions they currently own, their health/capacity, and where players should connect. It coordinates sessions, allocation, routing, handoffs and operational actions.
2. **Gameplay plane** — Unreal Engine dedicated-server processes. They are authoritative for active, real-time gameplay within their assigned world region or session: movement, combat, vehicles, nearby NPCs, harvesting interactions and replication to connected clients.
3. **Persistence and world-services plane** — backend domain modules, databases and background workers. They own durable accounts, characters, inventories, organisations, economy and political records, and process world events that do not need a continuously running Unreal simulation.

These are logical boundaries. They do not require one executable or virtual machine per box on day one. Start with a modular backend that can be deployed simply; split components into separate processes only when reliability, scaling, security or deployment requirements justify it.

### 3.2 What the “master server” is — and is not

**The master server is a logical control system**, not the Unreal game world itself.

It should:

- Maintain a trusted directory of available game servers and world regions.
- Register and monitor server processes.
- Coordinate region ownership and server leases.
- Resolve a player's next destination and issue short-lived connection credentials.
- Coordinate server draining, allocation, handoff and recovery.
- Provide authenticated operational controls and an audit trail.

It should **not**:

- Simulate every player, weapon, sandworm or vehicle.
- Replicate real-time actors to game clients.
- Write every movement update or gameplay tick to the database.
- Become the only process capable of serving every request.
- Allow a client to choose or declare its own authoritative server.

The control plane should be replaceable and horizontally replicable. Losing one API instance should not destroy the universe's durable state or make every gameplay process stop immediately. Game servers should have defined behaviour during temporary control-plane or database outages.

### 3.3 High-level system diagram

```mermaid
flowchart TB
    C[Unreal Game Clients]
    subgraph CP[Control Plane — Master Server System]
      API[Session and Control API]
      DIR[Universe Directory and Region Registry]
      ALLOC[Server Allocator and Lifecycle Coordinator]
      HAND[Handoff and Recovery Coordinator]
      OPS[Admin API and Audit]
    end
    subgraph GP[Gameplay Plane]
      GS1[Unreal Dedicated Server — Region A]
      GS2[Unreal Dedicated Server — Region B]
      DUEL[Separate Duel / Encounter Server]
    end
    subgraph BP[Backend Domains and World Services]
      ID[Identity and Account]
      CHAR[Character and Progression]
      INV[Inventory and Item Ownership]
      ORG[Organisations and Politics]
      ECO[Economy and Spice Transactions]
      SIM[Scheduled / Off-screen World Simulation]
    end
    DB[(PostgreSQL — Durable State)]
    CACHE[(Redis — Cache / Ephemeral Coordination, if justified)]
    BUS[(Event Broker — e.g. NATS JetStream, when needed)]
    MON[Metrics, Logs and Alerts]
    DASH[DUNE Command Dashboard]

    C -->|HTTPS: login / session / route| API
    API <--> DIR
    API <--> ID
    API <--> CHAR
    API -->|short-lived connection ticket| C
    DIR <--> ALLOC
    DIR <--> HAND
    ALLOC --> GS1
    ALLOC --> GS2
    ALLOC --> DUEL
    C <-->|authoritative gameplay connection| GS1
    C <-->|authoritative gameplay connection| GS2
    C <-->|duel connection| DUEL
    GS1 <--> INV
    GS1 <--> ECO
    GS2 <--> INV
    GS2 <--> ECO
    DUEL -->|validated final result| ORG
    DUEL -->|validated result / stakes| INV
    CHAR --> DB
    INV --> DB
    ORG --> DB
    ECO --> DB
    DIR --> DB
    SIM --> DB
    SIM <--> BUS
    BP <--> BUS
    CP <--> CACHE
    CP --> MON
    GP --> MON
    BP --> MON
    OPS --> DB
    DASH --> OPS
    MON --> DASH
```

This is a logical reference diagram. It does not prescribe the final number of deployments, servers, regions or database instances.

## 4. Architecture principles

These principles should guide every implementation and review.

1. **One logical universe.** Players should experience one connected world even when simulation is distributed across processes.
2. **Server authority.** Clients send inputs and requests; trusted servers validate important outcomes.
3. **One owner at a time.** A world region and a player character must never have two active authoritative writers at once.
4. **Durable state is not transient simulation.** Persist valuable outcomes and recovery checkpoints, not every frame of movement.
5. **Explicit domain ownership.** Accounts, characters, inventory, economy and organisations have clear owners and documented interfaces.
6. **Idempotent operations.** Retried requests and duplicated messages must not duplicate currency, items, ownership or rewards.
7. **Recoverability from the start.** Assume processes, networks and machines will fail; define how to resume safely.
8. **Scale by evidence.** Measure server tick time, replication, network bandwidth, database load and player behaviour before promising capacities.
9. **Modular first, distributed when justified.** Avoid an early microservice explosion and avoid Kubernetes until an actual operational need exists.
10. **Provider-neutral design.** Keep the hosting decision open until a real workload and deployment profile can be benchmarked.
11. **Security at boundaries.** Authenticate players, authenticate server processes, authorize service calls and audit privileged administration.
12. **Small validated steps.** Prove a small authoritative multiplayer slice before expanding to a continent-scale world.

## 5. Control plane: master server components

The following components are logical responsibilities. The first implementation may place several of them in one ASP.NET Core application and one or more background workers.

### 5.1 Session and control API

Responsibilities:

- Accept authenticated player session requests.
- Resolve account and character eligibility.
- Ask the universe directory for the correct destination.
- Issue a short-lived, single-purpose connection ticket.
- Expose authenticated server-registration and heartbeat endpoints.
- Expose controlled operational commands to trusted administrators.

The API should be stateless where practical so multiple instances can run behind a load balancer. It should not keep authoritative world state only in local memory.

### 5.2 Server registry

The registry stores the control-plane view of known server processes.

Minimum logical information:

| Field | Purpose |
|---|---|
| `server_id` | Stable identifier for a server process instance |
| `server_type` | Persistent world, duel, test, or other approved workload |
| `build_id` | Game/server build and configuration identity |
| `region_id` / `session_id` | Assigned workload, where applicable |
| `endpoint` | Private or player-connectable network endpoint, as appropriate |
| `lifecycle_state` | Starting, ready, draining, stopped, unhealthy, etc. |
| `health_observed_at` | Time of most recent accepted health report |
| `capacity_report` | Reported player/session capacity and current load; exact fields to be designed |
| `lease_epoch` | Current authority epoch for protected region work, when applicable |
| `registered_at` | Registration time |

The server registry must distinguish a process that has merely started from one that is ready to accept players. A process should only be routable after it has registered, passed readiness checks and acquired the required authority lease.

### 5.3 Server lifecycle coordinator / allocator

Responsibilities:

- Request or launch a server process using the selected hosting/supervision adapter.
- Supply a one-time or short-lived bootstrap credential.
- Wait for registration and readiness.
- Assign an eligible process to a region or session.
- Stop accepting new players when draining begins.
- Shut down cleanly after players have left or been transferred.
- Record failures and request replacement capacity when policy allows.

For local development, this can initially be a small process launcher or script. Production allocation may later integrate with a hosting provider or orchestration product. The blueprint does not yet choose AWS, Azure, bare metal, GameLift, Agones, Kubernetes or another platform.

Suggested target lifecycle states:

`Requested → Provisioning → Starting → Registering → Ready → Draining → Stopping → Stopped`

*(Note: In the current Server Registry v0.3/v0.4 implementation, processes register directly in `Registering` and transition via heartbeats to `Starting` or `Ready`, or `Unhealthy`, while `Draining` and `Quarantined` are operator-controlled states preserved across heartbeats.)*

Exceptional states include `Unhealthy` and `Quarantined`. A quarantined process must not receive new players or authoritative ownership until an operator or automated recovery policy clears it.

### 5.4 Universe directory and region registry

The directory maps logical world locations to their current authoritative server assignment.

It should answer questions such as:

- Which logical region contains this world location?
- Which process currently owns that region?
- Is that process healthy and accepting players?
- What endpoint should a validated player connect to?
- Is a transfer in progress?
- Is the destination a persistent region or a temporary session instance?

**Region boundaries are not defined in this document.** They should follow gameplay, geography, travel routes, population distribution and simulation load—not arbitrary server-count targets. The design must support the possibility that one process hosts more than one region or that one large region later requires subdivision.

### 5.5 Character/session ownership coordinator

A character must have one active gameplay authority at a time. This is separate from region ownership: a game server may own a region while a character is in the process of transferring out of it.

The coordinator should maintain a session/authority record containing:

- Character identifier.
- Active session identifier.
- Owning server identifier.
- Authority epoch or fencing token.
- Session state and expiry/heartbeat information.
- Transfer state, if a handoff is under way.

A second login should not silently create a second active copy of the same character. The policy for multiple characters on one account, simultaneous account sessions and reconnect grace periods is still an open product/security decision.

### 5.6 Handoff coordinator

The coordinator manages controlled movement between two gameplay server processes. It does not simulate movement; it coordinates transfer of authority and connection routing.

A handoff is not considered complete merely because the destination server has loaded a copy of the character. It is complete only when authority has transferred safely and the source can no longer accept authoritative input for that character.

### 5.7 Scheduled world simulation coordinator

The control/backend plane should schedule time-based world updates that do not require a continuously running Unreal gameplay simulation. Examples that appear in the game design include spice-field movement/depletion and longer-running faction or political activity.

Each scheduled operation needs:

- A unique operation or job identifier.
- A defined simulation period or target world-time.
- A version of the state it expects to update.
- Idempotent handling of retries.
- A durable record of completion/failure.
- A single-writer or lease mechanism for any partitioned world state.

Do not run two copies of the same scheduled update and apply it twice. Do not assume all off-screen behaviour has to be simulated at full frame rate.

### 5.8 Operations API and administration

All privileged operational actions should go through an authenticated admin API, not direct database edits or exposed game-server console commands.

Initial capabilities should include:

- View registered servers, regions, sessions and health.
- View current server build/configuration version.
- Mark a server for draining.
- Request a controlled restart or replacement.
- Inspect failed handoffs and recovery status.
- Inspect player/session routing state.
- Record operator identity, action, reason, timestamp and result.

Dangerous actions—such as forcing region ownership, deleting world data or changing ownership records—should require elevated permission and an explicit confirmation path. Some actions may require two-person approval in a production environment; this is a later security policy decision.

## 6. Gameplay plane: Unreal dedicated servers

### 6.1 Responsibilities

An Unreal dedicated server is authoritative for the active real-time simulation assigned to it. That includes, as appropriate to the game mode and region:

- Player movement and movement validation.
- Real-time combat, damage and ability outcomes.
- Nearby NPC and creature simulation.
- Vehicle and harvester simulation.
- Active harvesting and interaction outcomes.
- Replication of relevant live state to connected clients.
- Reporting validated durable outcomes to the appropriate backend domains.

The server must not trust a client to declare that it has hit another player, harvested a resource, acquired an item, transferred Solaris or changed ownership.

### 6.2 Unreal server and backend relationship

The Unreal process should not directly own every durable business record. It should request validated domain operations from the backend or publish authenticated gameplay events that domain services validate and commit.

Examples:

- A harvesting interaction is validated by the gameplay server. The resulting resource change is then committed through the resource/inventory domain using an idempotent operation identifier.
- A market purchase is not completed just because a client UI says it succeeded. The economy domain validates funds, listing state and item ownership, then commits the transaction.
- A duel server reports a completed match with a signed/validated result. The appropriate domain service validates the match/session and applies the agreed result and stakes in a durable transaction.

The initial integration may use synchronous HTTP/gRPC-style requests for simple operations. Asynchronous events can be added for work that should not block gameplay. The exact API and event contracts will be separate design artefacts.

### 6.3 Replication and network scaling

Unreal replication design is a gameplay-server concern, not a master-server responsibility. The master server chooses and monitors processes; it does not make replication efficient.

For the current Unreal Engine 5.8.4 project:

- Begin with the standard Unreal client/server authority model and the default replication path while establishing the first multiplayer prototype.
- Profile actor counts, relevancy, bandwidth, server frame time and replication cost.
- Evaluate Replication Graph for large actor populations and spatial relevance.
- Evaluate Iris in a controlled prototype before adopting it for the project.
- Keep replication strategy behind gameplay-facing boundaries so a replication-system decision does not infect unrelated backend contracts.

Epic's UE 5.8 documentation describes the replication system and exposes both Iris and Replication Graph documentation. The UE 5.8 Iris plugin index labels Iris a **Beta** feature and advises caution when shipping; therefore, this blueprint does not mandate Iris. See [UE 5.8 Networking and Multiplayer](https://dev.epicgames.com/documentation/en-us/unreal-engine/networking-and-multiplayer-in-unreal-engine), [UE 5.8 Iris plugin index](https://dev.epicgames.com/documentation/unreal-engine/API/PluginIndex/Iris?application_version=5.8) and [UE 5.8 Replication Graph API](https://dev.epicgames.com/documentation/unreal-engine/API/Plugins/ReplicationGraph?application_version=5.8).

### 6.4 Active and off-screen simulation

Use the hybrid model deliberately:

| Situation | Preferred simulation owner |
|---|---|
| Player movement and active combat | Unreal dedicated server |
| Nearby sandworm/creature interaction | Unreal dedicated server while actively simulated |
| Harvester operation with players/crew present | Unreal dedicated server |
| Long-duration spice-field depletion/movement | Backend scheduled world simulation, with defined handoff into active gameplay |
| Organisation membership and permissions | Organisation domain |
| Solaris balances and market transactions | Economy domain |
| Elections, war declarations and timed political state | Political/organisation domain, when rules are approved |
| NPC activity far from players | Backend simulation or a later lightweight simulation process, according to design and performance tests |

The boundary between active Unreal simulation and off-screen simulation must be explicit. For example, the backend should not move a spice field while a gameplay server is independently simulating the same field. The system needs a state version/authority transition when a world object moves between off-screen and active simulation.

### 6.5 Official duel servers

Official duels remain separate from the persistent world-server allocation path, as required by the current game design.

The master/control plane should:

1. Validate that an official duel has been created and is eligible to run.
2. Allocate or select a dedicated duel process.
3. Provide the process with the duel/session identity and a limited credential.
4. Route approved fighters and spectators to the duel server.
5. Receive the match result from the trusted server process.
6. Ask the relevant backend domains to validate and commit outcomes/stakes.
7. Close the duel session and release the process for reuse or shutdown.

The exact rules for fighter consent, stake locking, character loss and revival remain unresolved in the design document. The server architecture must support a validated result without hardcoding unresolved gameplay rules.

## 7. Backend domain boundaries

Start as a **modular backend**, not a fleet of independent microservices. The modules may initially run in one ASP.NET Core solution with separate API/application/domain boundaries and background workers. They must still own their data and expose documented interfaces.

| Domain | Owns | Must not be bypassed for |
|---|---|---|
| Identity and accounts | Account identity, login integration, access status | Authentication and account restrictions |
| Characters and progression | Character records, skills, paths, unlocks and progression | Character creation, progression and status changes |
| Inventory and items | Item ownership, quantities, storage and item state | Transfers, consumption, creation and destruction of valuable items |
| Organisations | Houses, clans, factions, membership, roles and permissions | Membership, leadership and organisation authority |
| Economy | Solaris ledger, market transactions, spice trades, contracts and later financial systems | Currency and economic transfers |
| Territory/world state | Region-owned persistent world facts, ownership and resource-field state | Territory and world ownership changes |
| Politics | Government, elections, leadership and political timers when rules are approved | Political outcomes and timed transitions |
| World directory/orchestration | Server registrations, region assignments, leases, sessions and handoffs | Server/region/character authority |
| Operations/audit | Administrative actions, operator identity and audit records | Privileged administration |

A logical domain boundary does not require a separate deployment. Modules must not directly modify another domain's tables. They should use a documented API or publish/consume a documented event.

## 8. Persistence and data ownership

### 8.1 Initial database recommendation

**PROPOSED:** PostgreSQL as the initial durable relational database, using one managed/local database cluster with logical schemas or clear module ownership boundaries. Do not start with a separate database server for every domain.

**PROPOSED:** Redis may be used for cache or short-lived coordination when there is a measured need. It must not become the only copy of valuable character, inventory, currency or world ownership data.

**PROPOSED:** NATS JetStream may be introduced for durable asynchronous messaging once there are multiple independent consumers or background workflows that justify it. The first prototype can use direct API calls and a transactional outbox without requiring a message broker on day one.

### 8.2 Data classes

| Data class | Examples | Storage/handling direction |
|---|---|---|
| Durable account and character state | Accounts, characters, progression, paths | PostgreSQL; backup and restore required |
| Valuable ownership state | Inventory, equipment, ships, buildings, territory, spice stock | PostgreSQL transactions and audit history |
| Economic state | Solaris balances, ledger entries, market trades, contracts | Transactional records; never trust client state |
| Persistent world state | Spice-field state, ownership, world timers, political state | Durable records with versions and scheduled updates |
| Runtime simulation state | Movement, current combat frame, nearby actor transforms | Memory on the authoritative Unreal process; checkpoint when needed |
| Session/coordination state | Active sessions, connection tickets, short-lived reservations | Short-lived control-plane storage with expiry and recovery rules |
| Telemetry | Metrics, traces and logs | Monitoring/logging system, separate from game-state database |

Do not write every movement frame to PostgreSQL. Save important state transitions, periodic checkpoints where required, and validated durable outcomes. The exact checkpoint policy must be measured and designed for each gameplay system.

### 8.3 Transaction integrity

The following are foundational requirements:

- Inventory transfers must be atomic: either the ownership change completes or it does not.
- Currency transfers must be represented by durable transaction records. A double-entry ledger is recommended for Solaris, while the money-creation policy remains an open game-design decision.
- Important commands must accept an idempotency/operation identifier.
- A repeated command must return the prior outcome or safely detect the duplicate; it must not create a second item or payment.
- Use optimistic concurrency/version checks where concurrent updates are possible.
- Maintain audit records for privileged and economically important changes.
- For a database write that must publish an event, use a transactional outbox pattern so the committed state and event publication cannot silently diverge.

Do not adopt full event sourcing for every game entity simply because the system uses events. A conventional transactional model plus an outbox is a simpler starting point; evaluate event sourcing only where its benefits are demonstrated.

### 8.4 Suggested logical record groups

These are conceptual records, not a final schema or migration specification:

- `GameServer` — process identity, type, build, endpoint and lifecycle state.
- `WorldRegion` — stable logical region identity and metadata.
- `RegionLease` — current owner, lease expiry, monotonically increasing fencing epoch and state version.
- `PlayerSession` — account/character session, owning server and session state.
- `CharacterAuthorityLease` — current process allowed to control a character.
- `TransferOperation` — source, destination, character, transfer status, state version and operation ID.
- `WorldStateVersion` — version/time marker for a durable world partition or object.
- `OutboxMessage` — committed event waiting to be published.
- `AdminAuditEntry` — actor, action, reason, timestamp and outcome.

The final schema should be created only after the first flows and consistency requirements are prototyped.

## 9. Authority, leases and split-brain prevention

This is one of the most important parts of the architecture.

### 9.1 Region authority

A region may have only one authoritative writer for its protected simulation state at a time.

The directory should grant an ownership lease containing:

- Region ID.
- Server process ID.
- Lease ID.
- Lease expiry/renewal state.
- A monotonically increasing **fencing token** (authority epoch).

A server must prove that its lease is current before it can commit protected region-state changes. When authority moves to another server, the new owner receives a larger fencing token. Any write bearing an older token must be rejected, even if the old process is still alive and believes it owns the region.

A heartbeat alone is not sufficient protection against split brain. Network partitions can leave an old server running after the control plane has decided it is unhealthy. Fencing is required at the durable write boundary, not just in the routing table.

### 9.2 Character authority

A character also needs one active controlling process. The character/session authority token is distinct from the region lease, because a player may transfer between two regions whose servers are both healthy and authoritative for their own regions.

A character authority change should be atomic and versioned. The source process must not accept gameplay input after the transfer has committed to the destination.

### 9.3 Failure assumptions

The design must tolerate:

- A game server process crash.
- A server becoming unreachable while continuing to run.
- A temporary control-plane outage.
- A database connection failure.
- A duplicate or delayed event.
- A destination server failing during player handoff.
- A restart while a region or duel session is active.

If the current authority cannot be proven, the safe default is to stop accepting new authoritative writes for the affected state until ownership has been resolved. Do not allow two writers merely to preserve availability.

## 10. Player login and connection workflow

The master server should resolve the destination and authorize a connection. The real-time gameplay connection should then be made to the assigned Unreal server rather than proxying every gameplay packet through the master server.

```mermaid
sequenceDiagram
    participant Client as Game Client
    participant API as Session API
    participant ID as Identity / Character Domain
    participant Dir as Universe Directory
    participant GS as Unreal Dedicated Server
    Client->>API: Request login/session
    API->>ID: Validate account and character
    ID-->>API: Account/character eligibility
    API->>Dir: Resolve character's world location
    Dir-->>API: Ready server + region assignment
    API-->>Client: Short-lived signed connection ticket + endpoint
    Client->>GS: Connect with ticket
    GS->>API: Validate ticket and character authority
    API-->>GS: Valid / rejected + authority metadata
    GS-->>Client: Accept and load character
```

The connection ticket should be:

- Short-lived.
- Signed or otherwise tamper-resistant.
- Bound to the intended account, character, server/session and build policy.
- Single-use where feasible, with replay protection.
- Free of long-lived secrets or unnecessary personal information.

The client must not be allowed to modify the endpoint, character ID or ticket claims and thereby select another user's character or another server's authority.

## 11. Region handoff workflow

A player moving between regions may need to move from one Unreal process to another. The first version can use an explicit transition/loading step; a seamless-feeling handoff is a later optimisation.

### 11.1 Proposed safe handoff

1. **Detect and request:** The source server detects an approaching boundary and requests a transfer for the character.
2. **Resolve destination:** The directory identifies the target region and its current healthy owner.
3. **Reserve destination:** The destination confirms it can accept the character and prepares a non-authoritative staged copy.
4. **Prepare source state:** The source validates the character state, stops initiating conflicting durable operations, and creates a versioned transfer package.
5. **Commit authority transfer:** The control/persistence layer atomically changes the character authority owner and increments its authority epoch.
6. **Activate destination:** The destination receives confirmation and may now accept authoritative input for that character.
7. **Release source:** The source destroys/releases its local copy only after destination acknowledgement.
8. **Complete routing:** The player client completes the network transition and receives the destination connection information/ticket as appropriate.

### 11.2 Handoff failure handling

- If destination reservation fails, the source retains authority and the player remains in the source region.
- If the source fails before authority transfer commits, recover from its latest valid checkpoint and durable records; do not activate the destination based only on a timed-out message.
- If authority transfer commits but the destination fails before activation, a recovery coordinator must reacquire the character through a new fenced authority epoch. Never let the source assume its old token is still valid.
- If the client disconnects during transition, the character remains attached to the committed authority/recovery workflow and can reconnect safely.
- A duplicate transfer request with the same operation ID must not create a second character copy.

### 11.3 Handoff acceptance tests

A handoff prototype is not complete until tests prove:

- One character never accepts input on two servers at once.
- Duplicate transfer messages do not duplicate inventory or character state.
- Failure before commit leaves source authority valid.
- Failure after commit can recover without reviving the old authority token.
- Character location and durable inventory survive a transfer and reconnection.
- Logs identify the source, destination, operation ID and authority epoch.

## 12. Persistent world simulation

The game world needs to continue changing even when no player is connected to a particular area. That does not require every NPC or creature to run at full Unreal frame rate while nobody is nearby.

### 12.1 Two simulation modes

**Active simulation:** Unreal server simulation for nearby, player-visible and interaction-sensitive events. It is responsible for real-time movement, combat, creature interactions, vehicle physics and immediate gameplay outcomes.

**Off-screen/time-based simulation:** Backend workers process durable state changes on a schedule or in response to domain events. Examples may include spice-field depletion/movement, long-duration production, contract expiry, political deadlines and selected NPC/faction decisions. Exact gameplay rules remain subject to design approval.

### 12.2 Active/off-screen transition

A world object or region must not be independently simulated in both modes. The transition should:

1. Identify the object's current authoritative simulation mode and state version.
2. Stop or fence the previous writer.
3. Transfer the latest durable/runtime checkpoint to the new authority.
4. Increment the state/authority version.
5. Begin updates under the new authority.
6. Reject delayed updates from the old authority.

This design should be tested first with one simple persistent world object before it is applied to spice fields, NPC groups or complex territory systems.

### 12.3 Time model

Use an explicit server-controlled world clock for scheduled simulation. Record timestamps in UTC for infrastructure and audit purposes, and define game-world time separately if the design later uses accelerated or calendar-based time.

Do not assume that “one real minute” equals “one game minute” until the game design decides it. Offline progression rates, catch-up after downtime and paused-world behaviour are open decisions.

## 13. Security model

### 13.1 Trust boundaries

Treat all client-supplied values as untrusted. The client may request an action, but the authoritative server/backend decides whether that action is valid.

Protect these boundaries:

- Client ↔ public session API.
- Client ↔ Unreal gameplay server.
- Unreal server ↔ backend domain API.
- Server process ↔ master control plane.
- Backend module ↔ backend module.
- Administrator ↔ DUNE Command/API.

### 13.2 Minimum security requirements

- Use TLS for public and service API traffic.
- Authenticate each server process with a unique credential or workload identity; do not use one permanent shared secret across all servers.
- Rotate/revoke server credentials and reject expired or revoked credentials.
- Use short-lived player connection tickets.
- Authorize every server's region/session access; registration alone must not grant ownership.
- Validate all economically important commands in the owning backend domain.
- Apply rate limits and abuse controls to public APIs and sensitive gameplay actions.
- Store secrets in environment-specific secret storage, never in Git.
- Restrict database access to the services that need it.
- Use role-based access control for administrators.
- Audit all privileged actions and high-impact economic/world-state changes.
- Keep development, test and production environments separated.

### 13.3 Anti-cheat boundaries

This blueprint establishes server authority, not a complete anti-cheat solution. Movement validation, combat validation, input-rate limits, suspicious-behaviour detection, replay analysis and sanctions need their own design and testing. No architecture can guarantee cheat prevention merely by using a dedicated server.

## 14. Reliability, recovery and operations

### 14.1 Server failure

On detecting a failed or unhealthy process:

1. Mark it unhealthy and stop routing new players to it.
2. Determine which region/session/character leases it held.
3. Prevent stale writes using fencing tokens.
4. Select a recovery target when one is available.
5. Restore from the latest valid checkpoint plus durable committed operations.
6. Grant new authority with a greater fencing epoch.
7. Allow affected players to reconnect or be routed to the recovered process.
8. Record the incident and recovery outcome.

Do not automatically claim that all in-memory combat or physics state can be restored exactly after a crash. The first recovery objective is protection of valuable durable state and safe player reconnection. The exact rollback/replay experience for in-progress encounters is a separate gameplay decision.

### 14.2 Graceful shutdown and deployment

A server should support a drain operation:

- Stop taking new players.
- Report itself as draining.
- Complete, cancel or transfer in-progress sessions according to policy.
- Save required checkpoints and flush durable operations.
- Release leases only when it no longer has authority to write.
- Shut down and report completion.

New server builds should be tested against the backend contract and persistent schema before they are allowed to take authority. Mixed build compatibility rules will be needed before rolling production deployments.

### 14.3 Backups and restoration

The durable database requires automated backups and a documented restore procedure. Before production, perform restore drills and measure actual recovery time and data-loss windows. A backup that has never been restored is not a proven recovery strategy.

### 14.4 Initial monitoring requirements

**Infrastructure and process:** CPU, memory, disk, process uptime, restarts, network bytes/packets, open connections.

**Gameplay:** connected players, server frame/tick time, actor counts, relevant actor replication, packet loss/latency, bandwidth per connection, game-thread and replication cost.

**Control plane:** server registration failures, missed heartbeats, lease renewals/failures, region assignments, routing failures, handoff duration/failures, ticket validation failures.

**Persistence/backend:** API latency/error rate, database connection and query health, transaction failures, outbox backlog, event-consumer lag, duplicate/idempotency rejections, backup health.

**World simulation:** scheduled jobs started/completed/failed, world-state version lag, simulation duration and retry count.

Every important operation should carry correlation identifiers so a login, transfer or economic operation can be followed through logs and traces without logging secrets.

## 15. Initial technology direction

The following are candidates, not approved production dependencies. Confirm current versions, compatibility, operating cost, deployment model and team familiarity when implementation begins.

| Area | Candidate | Initial use | Status |
|---|---|---|---|
| Game engine | Unreal Engine 5.8.4, primarily C++ | Client and authoritative gameplay | **DECIDED current project baseline** |
| Gameplay server | Unreal dedicated server | Active world and duel simulation | **PROPOSED; build and test required** |
| Backend | C# / ASP.NET Core | Session/control API and modular domain backend | **PROPOSED** |
| Durable database | PostgreSQL | Transactional account/game/world records | **PROPOSED** |
| Cache | Redis | Cache and selected ephemeral coordination | **OPTIONAL / PROPOSED** |
| Messaging | NATS JetStream | Durable asynchronous events when justified | **DEFERRED until needed** |
| Local environment | Docker Compose | Repeatable local backend/database environment | **PROPOSED** |
| Metrics | Prometheus + Grafana | Infrastructure and service monitoring | **PROPOSED** |
| Central logs | Grafana Loki or comparable system | Searchable service/server logs | **PROPOSED** |
| Admin UI | React + TypeScript | DUNE Command dashboard | **PROPOSED; later milestone** |
| Hosting/orchestration | Not selected | Run backend and game-server processes | **OPEN** |

### 15.1 Deployment guidance

- Start with Docker Compose for local backend dependencies and repeatable development.
- Run the first Unreal dedicated server locally or on one controlled test host.
- Keep the server-launch/allocator interface abstract enough to support a later provider integration.
- Do not introduce Kubernetes, a large microservice fleet or multi-region cloud infrastructure before there is a measured need.
- Select hosting after dedicated-server benchmarks, network requirements, expected operating model and cost estimates exist.

## 16. Scaling model and important limits

### 16.1 Horizontal world growth

The architecture should allow more Unreal server processes to be added as more logical regions or sessions are needed. It should also allow the directory to route players to a process based on region authority and health.

The exact world partitioning strategy remains open. Possible future boundaries include geographic regions, settlements, travel areas, deep-desert zones or other gameplay-defined partitions. These are examples only, not approved map divisions.

### 16.2 Large battles are a separate challenge

Splitting Arrakis into regions does **not** automatically make one enormous battle scalable. A dense battle in one location can still overload one simulation process through actor counts, AI, physics, replication, network bandwidth and combat calculations.

Large-battle scalability needs dedicated prototypes and load tests. Potential options—such as simulation/replication optimisation, interest management, multiple coordinated simulation processes or battle-instance design—must be evaluated against gameplay quality. Do not promise a player count in the architecture document before measurement.

### 16.3 Multi-region hosting

Geographic hosting regions may later reduce latency or provide resilience, but they introduce data placement, failover, replication and routing complexity. Do not confuse a **geographic cloud region** with a **game world region**. They are different concepts and must have separate identifiers and policies.

## 17. DUNE Command — operational dashboard direction

DUNE Command is the planned graphical operations centre. It should consume authenticated management APIs and observability systems; it should not connect directly to production databases or bypass service permissions.

Initial dashboard views:

1. **Universe overview:** overall status, world regions, server count/state and active players.
2. **Server detail:** process ID, build, uptime, CPU/memory, player count, tick/frame time and recent logs.
3. **Region directory:** region owner, lease epoch, health, population and transfer state.
4. **Player/session lookup:** current session, character, owning server and recent routing/transfer events, subject to admin permissions.
5. **World simulation:** scheduled jobs, world-state update lag and failed operations.
6. **Economy/organisation overview:** only as those systems and access controls mature.
7. **Incident/audit view:** failures, operator actions, recovery history and relevant correlation IDs.

The first dashboard should be read-only apart from a small set of safe, audited actions such as requesting a drain. High-risk controls should be added only after permission and confirmation flows exist.

## 18. Implementation roadmap and exit criteria

The architecture must be proven incrementally. These stages extend the existing handoff roadmap and do not mean the full universe is to be built before the first playable slice.

### Phase 0 — Architecture and dedicated-server feasibility

**Deliverables:**
- Review and approve this blueprint's key boundaries.
- Inspect the actual UE project and build configuration.
- Build a dedicated-server target for the current UE project, if the installed engine/toolchain supports the project setup.
- Run a local server process and connect at least two clients in a controlled test.
- Record the exact build/run steps and limitations.

**Exit criteria:**
- The dedicated server starts outside the editor as a distinct process.
- Two clients can connect to it and observe server-authoritative replicated gameplay.
- The build process is repeatable and documented.
- The current replication system is profiled at a basic level; Iris/Replication Graph remain evaluation items.

### Phase 1 — Backend and control-plane skeleton

**Deliverables:**
- Minimal ASP.NET Core API or selected backend equivalent.
- Local PostgreSQL environment.
- Server registration and heartbeat contract.
- Server lifecycle states and basic readiness checks.
- Basic universe directory with one test region.
- Structured logs and correlation IDs.

**Exit criteria:**
- A test server can register, heartbeat, become ready and be marked unhealthy/stopped.
- The directory returns the expected server for the test region.
- Restarting the backend does not erase server/game durable state.

### Phase 2 — Session and character persistence

**Deliverables:**
- Account/session integration, initially stubbed if necessary.
- Character record and load/save flow.
- Short-lived test connection ticket.
- Server-side ticket validation.
- Character authority lease or equivalent single-session guard.

**Exit criteria:**
- A player is routed to the correct test server.
- A character can disconnect and reconnect with durable basic data.
- A second simultaneous session cannot control the same character.

### Phase 3 — Inventory and safe transactions

**Deliverables:**
- Item ownership model.
- Atomic item-transfer operation.
- Idempotency and audit trail.
- Failure/retry tests.

**Exit criteria:**
- Inventory changes survive server restarts.
- Duplicate requests do not duplicate items.
- Failed transfers do not create or destroy value.

### Phase 4 — First Arrakis playable slice

**Deliverables:**
- Limited test area.
- One usable harvester.
- One sandworm gameplay loop.
- Small group of players.
- Basic harvesting/resource handling.
- Persistence for important outcomes.

**Exit criteria:**
- The small group can repeatedly complete the core loop.
- The server validates important interactions.
- Disconnects/restarts do not corrupt durable state.

### Phase 5 — Persistent world and social/economic domains

**Deliverables:**
- Basic Houses/clans and membership.
- Faction support.
- Initial Solaris ledger and spice ownership/transactions.
- Territory data model.
- First scheduled off-screen simulation.

**Exit criteria:**
- Domain ownership and permissions are enforced.
- Transactions are atomic and idempotent.
- One off-screen world-state update can run, retry and recover safely.

### Phase 6 — Multiple server processes and handoff

**Deliverables:**
- Region directory and leases.
- Multiple authoritative Unreal processes.
- Player routing between regions.
- Controlled handoff prototype.
- Server crash/recovery tests.
- Separate duel-server allocation prototype.

**Exit criteria:**
- No duplicate region or character authority during handoff.
- Player state remains consistent after transfer/recovery.
- Capacity and performance are measured, not guessed.

### Phase 7 — DUNE Command and production readiness

**Deliverables:**
- Authenticated management API and dashboard.
- Role-based permissions and audit history.
- Monitoring, alerting, backup/restore drills and deployment automation.
- Hosting and cost model based on benchmark evidence.
- Security review, incident procedures and load tests.

**Exit criteria:**
- Operators can identify and respond to server/world incidents.
- Backups can be restored and recovery objectives measured.
- Deployment and rollback procedures are documented and tested.
- Hosting/provider choice is justified by measured requirements.

## 19. Key risks and mitigations

| Risk | Why it matters | Mitigation |
|---|---|---|
| One giant Unreal process becomes a hard limit | A single process cannot be assumed to carry the entire long-term universe | Treat the universe as one logical world distributed across authoritative processes |
| Split-brain region ownership | Two processes could mutate the same world state | Leases, monotonically increasing fencing tokens and write validation |
| Character duplicated during handoff | Players could duplicate items or control two copies | Separate character authority token, atomic handoff and idempotent operations |
| Economy/inventory corruption | Duplication or loss can damage the player-driven economy | Domain-owned transactions, ledger/audit trail, idempotency and failure tests |
| Overengineering too early | Infrastructure could consume effort before a playable game exists | Modular monolith, Docker Compose locally, stage-gated implementation |
| Dense battle overload | Geographic region splitting does not solve one concentrated battle | Separate battle prototypes and measured replication/simulation optimisation |
| Unclear off-screen simulation rules | Backend and Unreal could both update the same state | Explicit active/off-screen authority and versioned transitions |
| Hosting cost/lock-in | Production assumptions may be expensive or hard to change | Keep hosting open; benchmark and use a replaceable allocation adapter |
| Unproven dedicated-server build | Current template project may need configuration/target work | Make dedicated-server feasibility Phase 0, before backend expansion |
| Dune intellectual-property rights | Public/commercial distribution using Dune requires rights-holder permission, as noted in the design document | Treat licensing as a separate release/business dependency; do not assume this blueprint grants rights |

## 20. Open decisions register

These questions remain open and should be resolved only when the relevant prototype or game-design stage needs them.

### Architecture and infrastructure

- **OPEN:** What does the owner intend “hybrid” to mean beyond the active-Unreal/off-screen-backend interpretation used here?
- **OPEN:** Which hosting environment/provider will run the first public test and eventual production environment?
- **OPEN:** What are the target regions/latency requirements for the player base?
- **OPEN:** What is the logical partitioning of Arrakis, and what gameplay boundaries define a region?
- **OPEN:** Can a server process host multiple regions in the first deployment, or should the initial prototype use one process per region for clarity?
- **OPEN:** What are the expected population and peak-concurrency targets? No numbers are approved yet.
- **OPEN:** What recovery objectives are required for player/world state?

### Gameplay and persistence

- **OPEN:** Which parts of the world progress while no players are nearby, and at what game-time rate?
- **OPEN:** What happens to in-progress combat/vehicles/creatures if a server crashes?
- **OPEN:** Are world seasons ever introduced, and if so, which data persists between seasons?
- **OPEN:** What is the final war/battle-window rule? The source design shows a change from the original 60% online requirement to a preferred scheduled-window approach.
- **OPEN:** What is the exact economy, money-creation and CHOAM model?
- **OPEN:** What are the final official-duel stake, consent, permanent-death and revival rules?

### Technology and implementation

- **OPEN:** Confirm C#/.NET, PostgreSQL, Redis and NATS after a focused compatibility/operations review.
- **OPEN:** Which identity/authentication provider will be used?
- **OPEN:** Which Unreal replication system is best for the game's measured actor and connection patterns?
- **OPEN:** What server build, packaging and deployment automation is required for UE 5.8.4?
- **OPEN:** Which transport and API contract style should be used for each boundary?

## 21. First technical work items

The immediate next work should be narrow and testable. Do not begin by generating the entire backend or adding every proposed technology.

1. **Inspect the current repository and Unreal targets.** Record current modules, target files, engine version and build configuration. Do not change project files until the required changes are understood.
2. **Prove dedicated-server feasibility in UE 5.8.4.** Create or configure the dedicated-server target only after checking the current project and installed toolchain. Build, launch and test it locally.
3. **Write a minimal server lifecycle contract.** Define registration, heartbeat, readiness, drain and failure states without adding production orchestration.
4. **Build a small local control-plane prototype.** One backend API, one database, one test region and one server process are enough to prove registration and routing.
5. **Integrate character session and persistence.** Only after the basic server process can be reliably registered and routed.

### Initial prototype acceptance checklist

- [ ] Dedicated server process builds and launches outside the Unreal Editor.
- [ ] Two clients connect to that process.
- [ ] Gameplay-critical state is server-authoritative.
- [ ] Backend can register the process and receive heartbeats.
- [ ] Backend can mark the process ready/unhealthy/draining.
- [ ] Universe directory maps one test region to that process.
- [ ] Player session receives a short-lived ticket for the correct process.
- [ ] Reconnect does not create a second active character authority.
- [ ] Important character state survives a backend/game-server restart.

## 22. External technical references

These links provide supporting Unreal Engine documentation for the current engine line. They do not replace testing against the exact installed UE 5.8.4 build.

- [Epic — Unreal Engine 5.8 Networking and Multiplayer](https://dev.epicgames.com/documentation/en-us/unreal-engine/networking-and-multiplayer-in-unreal-engine)
- [Epic — Unreal Engine 5.8 Testing Multiplayer](https://dev.epicgames.com/documentation/en-us/unreal-engine/testing-multiplayer-in-unreal-engine)
- [Epic — Unreal Engine 5.8 Iris plugin index](https://dev.epicgames.com/documentation/unreal-engine/API/PluginIndex/Iris?application_version=5.8) (labelled Beta in the documentation; evaluate before adopting)
- [Epic — Unreal Engine 5.8 Replication Graph API](https://dev.epicgames.com/documentation/unreal-engine/API/Plugins/ReplicationGraph?application_version=5.8)

## 23. Change control

Any change to a core architectural boundary should be documented before implementation depends on it. Create an ADR for decisions involving:

- World topology or region ownership.
- Hosting provider or orchestration platform.
- Durable database or transaction model.
- Authentication and server identity.
- Unreal replication strategy.
- Player handoff and authority model.
- Persistent-world time/simulation model.

Each ADR should state context, options considered, decision, consequences, status and date. Superseded decisions should remain in the repository for historical context rather than being silently erased.

---

**End of draft blueprint.** The next review should focus on confirming the interpretation of “hybrid”, validating the control/gameplay/persistence boundaries, and agreeing the Phase 0 dedicated-server feasibility test. No production deployment, player-capacity figure or hosting commitment is implied by this document.

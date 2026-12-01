# DUNE --- Project & Architecture Handoff

## Master briefing for GitHub Copilot, Claude, and future collaborators

**Document version:** 1.0\
**Date:** 1 December 2026\
**Project owner:** Rhudi\
**Status:** Foundational project brief; architecture recommendations are
provisional until validated\
**Repository role:** This document is the shared starting point for all
AI-assisted and human development.

------------------------------------------------------------------------

## 1. Why this document exists

This document gives every AI assistant and collaborator the same
understanding of the project, its intended game, its proposed technical
architecture, the division of responsibilities, and the rules for making
changes.

The aim is to prevent separate assistants from inventing incompatible
systems, duplicating work, or treating an early idea as a final
decision.

**GitHub is the centre of truth.** The repository must contain the
current authoritative design, architecture decisions, technical
specifications, code, tests, and project status. Chat conversations are
useful working sessions, but decisions are not authoritative until they
are reflected in the repository.

Read this document before proposing or changing major systems. When the
repository contains a newer or more specific approved document, follow
that document and update this handoff if necessary.

### Important working principles

1.  Preserve the project owner's stated design decisions and
    terminology.
2.  Clearly distinguish an agreed direction, a preference, an idea, a
    recommendation, and an unresolved question.
3.  Do not silently turn an idea into a committed feature.
4.  Prefer a small, testable implementation over a large speculative
    framework.
5.  Design for the eventual persistent universe, but implement in
    manageable stages.
6.  Never invent an API, database table, event, configuration key, or
    Unreal class and assume it already exists. Inspect the repository
    first.
7.  Do not make destructive or irreversible changes without explaining
    the impact and obtaining approval.
8.  Record important architectural decisions in the repository.
9.  Security, persistence integrity, server authority, and
    recoverability are foundational requirements, not later polish.
10. The project is long-term. Avoid shortcuts that make the first
    prototype impossible to evolve, but also avoid premature enterprise
    complexity.

------------------------------------------------------------------------

## 2. Project vision

The project is a massive, brutal, open-world Dune-inspired RPG survival
game. Its inspirations include **Dune: Awakening** and **EVE Online**,
particularly the scale of a player-shaped economy and political world.

The central fantasy is that players participate in the economy, control
spice production, build organisations, fight over territory, and
influence who holds power.

The intended game includes:

-   A persistent open world, initially centred on Arrakis.
-   Harvesters, spacecraft, aircraft, bases, suits, armour, weapons, and
    abilities.
-   Player-created Houses and clans, plus game-run factions for players
    who prefer solo or independent play.
-   A player-driven economy and political system.
-   Spice as a valuable commodity and a gameplay system.
-   Deep character paths, progression, quests, and specialisations.
-   Skill-based sword combat and consequential warfare.
-   A world that continues to exist and simulate activity when
    individual players log off.

### The most important world principle

The owner's preferred direction is **one persistent universe that runs
continuously**, rather than a collection of disconnected seasonal
worlds. This does not mean the entire universe must run inside one
Unreal Engine process or on one physical machine.

The technical recommendation is to create one logically unified universe
using multiple authoritative game-server processes and backend services.
Players should experience one connected persistent world even though the
simulation is distributed behind the scenes.

Separate servers are preferred for official duels. Seasons remain a
possible alternative, not a current decision.

### Initial playable slice

The owner's own suggested starting point is deliberately small:

-   One harvester.
-   One sandworm.
-   A few players/friends.

This is an important scope-control principle. The first playable version
should prove the core gameplay and technical foundations, not attempt to
implement the entire universe.

------------------------------------------------------------------------

## 3. Source-of-truth and decision status

The original design basis is **"Dune Game: Design Document", dated 30
November 2026**. It explicitly states that items marked **Idea** are
suggestions rather than agreed decisions; other items are current
decisions or preferences.

Use these labels in all project documentation:

  -----------------------------------------------------------------------
  Label                   Meaning                 How to handle it
  ----------------------- ----------------------- -----------------------
  **DECIDED**             The owner has           Preserve unless the
                          explicitly chosen this  owner changes it
                          direction               

  **PREFERRED**           The owner currently     Design around it while
                          favours it, but it is   keeping alternatives
                          not fully locked        possible

  **IDEA**                A proposal in the       Do not implement as a
                          original design         requirement without
                          document                approval

  **PROPOSED**            A technical             Validate, document, and
                          recommendation from the obtain approval before
                          architecture work       treating as locked

  **OPEN**                A question that still   Do not guess; identify
                          needs a design decision consequences and
                                                  options

  **DEFERRED**            Deliberately postponed  Do not expand scope
                          to a later development  without a reason
                          stage                   
  -----------------------------------------------------------------------

If two documents conflict, do not quietly choose one. Identify the
conflict, state which document and decision are involved, and ask the
owner or propose a documented resolution.

------------------------------------------------------------------------

## 4. Game design overview

### 4.1 Houses, factions, and independent players

Current direction:

-   Players can form Houses and clans.
-   Solo players should have meaningful alternatives, such as joining
    game-run factions like the Fremen or smugglers.
-   Independent players may hunt bounties and gather spice.
-   Game-run factions are expected to have entry requirements and likely
    NPC questlines.
-   Player-run organisations may choose open membership, requirements,
    or invite-only membership.

Ideas, not yet confirmed:

-   Houses owning fiefs.
-   Spice quotas attached to fiefs.
-   Political marriages and alliances.
-   House representation and voting in the Landsraad.

The architecture should support organisations, membership, roles,
permissions, and territorial ownership without hardcoding the final
political rules.

### 4.2 Emperor and government

Current direction:

-   A large majority of players can vote someone onto the throne.
-   An Emperor can be overthrown through war, assassination, or cutting
    off spice.
-   Following an assassination, the ruling government gets an
    opportunity to fight to retain power and elect a new leader before
    the previous leader can attempt to regain power.
-   The Emperor and government can set taxes within sensible limits.

Ideas:

-   Landsraad voting weighted by land and spice.
-   The Guild refusing transport to a tyrant.

Open design work includes the exact voting threshold, eligibility,
election timing, succession rules, anti-collusion protections, and how
the game handles inactivity or a vacant throne.

### 4.3 War and protection

The original design included a rule requiring the leader and at least
60% of members to be online before an attack or war. The preferred
direction has since moved towards:

-   War declarations with notice.
-   Scheduled battle windows.
-   Deputies being able to act for an organisation.
-   Turnout based on recently active members.

Personal characters, personal items, and personal buildings should be
safe while their owners are offline.

New players should only be attackable by players within a defined level
range, except during clan wars.

**OPEN:** Confirm whether scheduled battle windows fully replace the
original 60% online rule. Do not implement either rule as final until
resolved.

### 4.4 Combat, duels, and death

Sword combat is intended to be a showpiece: intense, flowing,
expressive, and decided primarily by player skill.

Current direction:

-   Players aim strikes with mouse or thumbstick.
-   Attack inputs can chain into combos.
-   Parries, grabs, pushes, and free movement allow outpositioning and
    deception.
-   Shields play a major role.
-   Multiple fighting styles should be viable; no style should be
    inherently strongest by default.
-   Shooting should be simpler, with weapon choice creating differences.

Combat ideas:

-   Fast strikes bounce off shields.
-   Slow thrusts pierce shields.
-   Feints punish early parries.
-   Stamina, stances, and off-hand knives add depth.

Official duels:

-   Two clans select a fighter.
-   Both sides agree the stakes, potentially including players, land,
    clan destruction, items, or ships.
-   Duels take place on separate servers.
-   Spectators can watch.

Ideas for duel safeguards include consent from champions and staked
players, locking stakes before fighters are named, and limiting the
duration of a staked player's service.

Death rules are **still tentative**:

  -----------------------------------------------------------------------
  Death context                       Current proposal
  ----------------------------------- -----------------------------------
  Official duel                       Character is permanently lost

  Other deaths                        Lose cheap/common items and
                                      materials, plus half of expensive
                                      materials; keep skills, worn gear,
                                      and carried weapons
  -----------------------------------------------------------------------

Possible item-economy ideas include permanent gear wear or weapon drops
in high-risk areas and wars.

Open conflicts to resolve:

-   A male Bene Gesserit route holder may be revived, but official duel
    death is intended to be permanent. Does revival apply to duel
    deaths?
-   How can the economy maintain item demand if worn gear and weapons
    usually survive death?
-   Are special route powers active in official duels, and how do they
    interact with the skill-first combat goal?

Do not finalise death, item-loss, or revival systems until these
conflicts are resolved.

### 4.5 Harvesters, ships, aircraft, and travel

Current direction:

-   Many spacecraft and aircraft are planned, with
    customisable/swappable weapons.
-   A typical clan harvester should need around 4--8 crew.
-   Smaller harvesters should support solo players.
-   Players work together to build harvesters, Guild ships, and bases.
-   Ships can be boarded and stolen.
-   Hostage-taking is possible, mainly as roleplay.

Ideas:

-   Harvester roles such as driver, spotter, refinery operator,
    engineer, gunner, and carryall pilot.
-   Weight, power, and weapon-mount limits, so heavy armament competes
    with cargo capacity.

Guild navigation:

-   Anyone may become a Guild Navigator without being locked out of
    other play.
-   Navigators primarily make travel safer for large ships carrying
    large amounts of spice.
-   Small ships and groups should retain more freedom, so solo players
    can reach other planets.

Ideas include charted slower routes for small ships, blind-jump risks
for large haulers without a Navigator, and faster routes for skilled
Navigators.

### 4.6 Planets

The long-term goal is to include every planet from the books, and
possibly more, over time.

The proposed initial release is Arrakis. Potential later planets include
Caladan, Giedi Prime, Salusa Secundus, Ix, Wallach IX, and Kaitain.
These are ideas for a release path, not a locked content schedule.

The architecture should avoid assuming that Arrakis is the only possible
world, but the first implementation should focus on Arrakis.

### 4.7 Economy and spice

Current direction:

-   Player-run economy.
-   One currency.
-   A galaxy-wide market, with smaller markets allowed.
-   CHOAM shares can be traded; the largest holders receive rewards.
-   The Emperor needs multiple income sources to cover larger payments
    to CHOAM.
-   Player loans, contracts, and insurance should allow betrayal and
    manipulation.
-   It is an open concern that the Emperor should not have excessive
    control over money creation.

Ideas:

-   A neutral, rule-run CHOAM bank issues Solaris.
-   Taxes, fees, and repairs remove currency from circulation.
-   Goods remain physically where listed until shipped, creating
    hauling, piracy, and smuggling gameplay.
-   Income sources include taxes, trade licences, fief auctions, and
    dividends.
-   Contracts may use deposits; loans may be backed by ships or land.

Spice:

-   Spice can be sold.
-   Spice unlocks abilities.
-   Spice powers safe navigation.
-   Spice provides health benefits.
-   Use changes a character over time and can cause addiction.
-   A cure exists but should be extremely difficult to obtain.
-   Spice fields move and run out.
-   Clans scout, plan harvests, and fight over fields.
-   Houses may own spice land and charge others to harvest it; other
    players may attempt to harvest unnoticed.

A foresight mechanic in duels is under consideration, potentially
granting a guaranteed dodge or hit. One idea is a single vision per
fight, signalled visually, with separate spice/no-spice duel rules. This
is not approved.

**Technical implication:** currency, ownership, market listings,
contracts, shares, and spice transactions must be server-authoritative
and transactionally safe. Never trust a client to award currency,
transfer an item, or decide ownership.

### 4.8 Character paths and powers

Candidate paths from the design document:

  Path                   Intended role
  ---------------------- ------------------------------------------
  Bene Gesserit          Voice, truthsaying, body control
  Mentat                 Analysis, prediction, plotting
  Guild Navigator        Safe space routes through spice
  Fremen                 Desert survival, worm riding, crysknives
  Swordmaster of Ginaz   Elite duelling and teaching
  Suk doctor             Conditioned physician
  Sardaukar              Imperial elite soldier
  Master of Assassins    Spymaster, poisons, protection
  Tleilaxu               Gholas and Face Dancers
  Ixians and smugglers   Advanced machines and illicit trade

Every book path is a candidate. One character may hold two paths, and
there should be no server-wide limit on how many players can hold a
path.

Players should have freedom to leave or betray a path, with a unique
cost beyond losing gear. Betrayal may remain secret until discovered,
allowing double agents.

Ideas include path-specific betrayal consequences and a small ability
reward for surviving the Reverend Mother ordeal.

### 4.9 Male Bene Gesserit route and gholas

The male Bene Gesserit route is envisioned as an exceptionally
difficult, rare, feared achievement that makes its holder a major
target.

The design document describes very high power in open-world play and
official duels, and says holders may be tracked after using their powers
in combat. A dead holder may be brought back with weaker powers.

These are high-impact balance proposals, not fully resolved mechanics.
Do not build a final progression or combat balance system around assumed
numerical rankings.

Gholas, if included, should be among the longest and most expensive
tasks. Tleilaxu abilities may focus more on raising NPCs, such as
legendary trainers or strategists.

------------------------------------------------------------------------

## 5. Proposed technical architecture

This section records the current architecture recommendation. Most of it
remains a **PROPOSED** technical direction, not an irreversible
commitment. The engine version and initial development direction are
**DECIDED** in [ADR-001](docs/architecture/decisions/ADR-001-unreal-engine-version.md);
the detailed architecture and gameplay decisions described here remain
open or proposed. The design goal is to support a single persistent
universe without trying to run the whole universe in one Unreal process.

### 5.1 Core architectural model

Use two major planes:

**Gameplay plane** - Unreal Engine dedicated server processes. - Each
process owns and simulates the gameplay area or encounter assigned to
it. - Game servers are authoritative for real-time gameplay. - Separate
server allocation for official duels and other controlled encounters. -
The design should eventually support multiple regions and controlled
player handoffs.

**Control and persistence plane** - Backend services manage identity,
characters, inventory persistence, organisations, economy, politics,
world directory, and scheduled simulation. - Databases store durable
state. - Messaging communicates changes between backend domains. -
Operations tooling monitors and administers the universe.

Players should experience a coherent universe even though its simulation
is distributed.

### 5.2 Initial recommended technology stack

The engine-version and initial gameplay direction are **DECIDED** in
[ADR-001](docs/architecture/decisions/ADR-001-unreal-engine-version.md).
The other entries are proposed starting choices; confirm compatibility
and project constraints before treating them as locked.

  -----------------------------------------------------------------------
  Area                    Proposed technology     Purpose
  ----------------------- ----------------------- -----------------------
  Game engine             Unreal Engine 5.8.4,    Client and
                          primarily C++           authoritative gameplay
                                                  simulation

  Multiplayer             Unreal dedicated        Server-authoritative
                          servers and replication real-time play

  Backend                 C# / ASP.NET Core       APIs and persistent
                                                  game services

  Primary database        PostgreSQL              Durable transactional
                                                  data

  Cache / transient       Redis                   Cache, short-lived
  coordination                                    state, coordination
                                                  where appropriate

  Event messaging         NATS JetStream          Durable asynchronous
                                                  domain events

  API styles              REST initially; gRPC    Service and game-server
                          where justified         communication

  Local containers        Docker / Docker Compose Reproducible developer
                                                  environment

  Monitoring              Prometheus + Grafana    Metrics and dashboards

  Logging                 Grafana Loki or a       Searchable service logs
                          comparable central log  
                          system                  

  Admin dashboard         React + TypeScript      DUNE Command operations
                                                  interface

  Source control          GitHub                  Authoritative code and
                                                  documentation
  -----------------------------------------------------------------------

Do not introduce Kubernetes at the start. Begin with Docker Compose for
local development. Evaluate Kubernetes, Agones, AWS GameLift, or other
orchestration/hosting solutions only when the measured operational
requirements justify them.

Do not choose a cloud provider or production hosting arrangement before
workload and cost benchmarks. Keep services portable where practical.

### 5.3 Backend domain boundaries

Start with a modular backend. Do not create a separate microservice for
every feature on day one. These are logical domains that can initially
live in a smaller number of deployable applications or modules.

1.  **Identity and account domain**
    -   Account identity and authentication integration.
    -   Player account status and access.
    -   Secure session/token handling.
2.  **Character domain**
    -   Character records and progression.
    -   Skills, paths, unlocks, and character status.
    -   Character creation and recovery.
3.  **Inventory and item domain**
    -   Item ownership and quantities.
    -   Equipment and storage.
    -   Item transfer, loss, repair, and destruction records.
    -   Idempotent transaction handling.
4.  **Organisation and political domain**
    -   Houses, clans, factions, membership, roles, and permissions.
    -   Leadership, succession, alliances, and declarations.
    -   Landsraad and Emperor systems when rules are approved.
    -   Territory and fief ownership when designed.
5.  **Economic domain**
    -   Solaris balances and ledger.
    -   Spice ownership and trading.
    -   Market listings and purchases.
    -   CHOAM shares, loans, insurance, contracts, fees, and taxes as
        designed.
6.  **World directory and orchestration domain**
    -   Region identifiers and server assignments.
    -   Server health, capacity, endpoints, and lifecycle.
    -   Player-to-server routing.
    -   Handoff coordination and recovery.
7.  **World simulation domain**
    -   Scheduled and off-screen world updates.
    -   Spice-field movement/depletion/regeneration.
    -   NPC faction activity and timed events.
    -   Contract expiry, political timers, and other background
        processes.
8.  **Operations and administration domain**
    -   Administrative actions and permissions.
    -   Audit trail.
    -   Server and service status.
    -   Operational controls.

These domains should have explicit ownership of their data. Other
domains should use documented APIs or events rather than directly
modifying their tables.

### 5.4 World regions and server authority

Arrakis may eventually be divided into simulation regions, for example
northern desert, southern desert, spice territories, settlements,
Imperial territories, and deep desert. These names are illustrative, not
a final map.

A world directory should know: - Region ID. - Current authoritative
server/process. - Server health and capacity. - Endpoint and region
metadata. - Ownership/lease information. - Handoff and recovery state.

A future region handoff should broadly follow this sequence:

1.  Player approaches a region boundary.
2.  The directory identifies the destination server.
3.  The source server prepares a transferable player state.
4.  The destination validates and accepts that state.
5.  Authority transfers using a controlled ownership/lease mechanism.
6.  The source releases the player after successful transfer.

Prevent two servers from simultaneously owning the same character or
inventory state. Use versioned state, leases, unique operation IDs, and
fencing/ownership tokens where appropriate.

**Important:** dividing the map into regions does not automatically
solve huge battles. A dense battle in one location still requires
separate scaling, replication, and simulation work. Benchmark before
promising player counts.

### 5.5 Unreal networking principles

-   Dedicated servers are authoritative.
-   Clients send requests; they do not decide final outcomes.
-   The server validates movement, combat, damage, item changes,
    harvesting, rewards, and other consequential actions.
-   Replicate only the state clients need.
-   Do not send every world detail to every player.
-   Evaluate Unreal Replication Graph and Iris through prototypes and
    profiling rather than adopting either by assumption.
-   Do not persist every movement update to PostgreSQL.
-   Define how a game server checkpoints important state and recovers
    after a crash.

### 5.6 Persistence and database rules

PostgreSQL is proposed as the primary durable store. Initially, use one
managed database cluster with clear logical schemas/modules rather than
creating a separate database for every domain.

Durable data may include: - Accounts and characters. - Skills and
progression. - Inventory and ownership. - Houses and membership. -
Currency and transaction ledger. - Spice ownership and market
transactions. - Contracts, shares, loans, and insurance. - Territory and
political state. - Combat outcomes and audit records.

Data should be classified:

  -----------------------------------------------------------------------
  Class                   Examples                Handling
  ----------------------- ----------------------- -----------------------
  Durable                 Currency, item          Transactional
                          ownership, character    persistence
                          progression,            
                          organisation ownership  

  Frequently changing     Region snapshots,       Controlled
                          selected world state    snapshots/checkpoints

  Temporary               Cache, transient        Cache/in-memory with
                          presence, short-lived   explicit expiry
                          coordination            
  -----------------------------------------------------------------------

Redis is not the authority for permanent ownership or currency.

**Economic integrity requirements** - Every valuable operation has a
unique transaction/operation ID. - Operations are idempotent so retries
cannot duplicate rewards. - Transfers are atomic. - The system records
an auditable ledger. - Validate balances and item quantities on the
server. - Avoid partial transactions that remove an item without paying
the seller, or pay a seller without transferring the item. - Use
concurrency control to prevent double spending and duplicate item
transfers.

### 5.7 Event-driven integration

NATS JetStream is the proposed event backbone, subject to validation.

Events should describe facts that have occurred, not commands that
another service must blindly obey.

Illustrative events: - `CharacterCreated` -
`CharacterProgressionChanged` - `InventoryItemTransferred` -
`CurrencyLedgerEntryCreated` - `MarketListingCreated` -
`MarketOrderCompleted` - `HouseMembershipChanged` -
`WarDeclarationAccepted` - `BattleWindowScheduled` -
`TerritoryControlChanged` - `SpiceFieldStateChanged` -
`GameServerHealthChanged`

These are examples only. Before implementing events, define their owner,
schema, version, unique ID, timestamp, correlation ID, and
delivery/retry behaviour.

Consumers must tolerate duplicate delivery. Use an outbox/inbox or
equivalent reliable publishing/consumption pattern for important state
changes. Do not assume a message is delivered exactly once.

### 5.8 Example political-to-gameplay flow

A future war flow may look like this:

1.  Political domain validates a war declaration.
2.  Political domain creates the scheduled battle window.
3.  World directory allocates the required gameplay server(s).
4.  Players and organisations are notified.
5.  Authoritative battle server runs the battle and records the result.
6.  A validated result is sent to the political domain.
7.  Political domain updates territorial control and records the
    outcome.

The battle server should not independently rewrite political ownership
in the database.

### 5.9 DUNE Command --- operations dashboard

A custom web application is proposed for administering the universe. It
is separate from the in-game user interface.

Proposed stack: - React + TypeScript frontend. - ASP.NET Core management
API. - WebSockets or server-sent events for live updates where useful. -
PostgreSQL audit records. - Grafana for infrastructure and service
metrics.

Possible modules: - Command overview. - Universe map. - Server
control. - Player operations. - House management. - Economic
intelligence. - Political intelligence. - Infrastructure. - Database
operations. - Logs and diagnostics. - Deployment status.

Security requirements: - Browser talks to authenticated management APIs,
never directly to game-server operating systems or the database. -
Role-based access control. - Multi-factor authentication for privileged
access. - Audit every sensitive administrative action. - Separate
read-only permissions from actions that change inventory, currency,
territory, or player status. - Require explicit confirmation for
destructive operations. - No hidden admin backdoor in game clients or
server builds.

------------------------------------------------------------------------

## 6. Security and trust boundaries

Assume clients can be modified and players may actively attempt to
exploit the game.

-   Server-authoritative gameplay is mandatory.
-   Validate all client inputs and requests.
-   Never trust client-reported currency, inventory, damage, kill
    results, harvest yields, or ownership.
-   Keep database credentials and service secrets out of source control.
-   Use least-privilege service accounts.
-   Keep databases on private networks.
-   Encrypt sensitive traffic and backups.
-   Maintain immutable or tamper-evident audit records for high-impact
    operations.
-   Protect login and public endpoints against abuse.
-   Plan DDoS protection for public game services.
-   Backups must be tested by restoring them.
-   Define recovery procedures for server crashes and partial outages.
-   Treat admin actions as high risk and log them.

Do not implement anti-cheat by relying on client-side secrecy. The
server must independently validate consequential outcomes.

------------------------------------------------------------------------

## 7. Hosting and infrastructure strategy

Hosting is undecided. Choose based on real workload, operational
complexity, latency, and cost.

Suggested stages:

**Development** - Developer PC. - Local Unreal client and dedicated
server. - Docker Compose backend. - Local PostgreSQL and Redis. - Local
logs and metrics.

**Integration / testing** - A home server or rented compute. - Multiple
Unreal dedicated-server instances. - Separate test database. - Automated
builds and deployment. - Simulated player load and failure testing.

**Production** - Cloud or dedicated hosting selected after benchmarks. -
Redundant backend services where required. - Protected and backed-up
database. - Automated server provisioning and health checks. -
Monitoring, alerting, incident response, and disaster recovery. -
Geographic deployment only where player latency and population justify
it.

A rough development-host target previously discussed was 16+ CPU
threads, 64 GB RAM, 1--2 TB NVMe, and 1 Gbps networking. This is only a
planning target, not a minimum Unreal requirement or a production
capacity guarantee. Profile actual workloads before buying hardware.

Potential technologies to evaluate later include AWS GameLift, Agones,
Kubernetes, and dedicated game-server hosting. No provider is selected.

------------------------------------------------------------------------

## 8. Development roadmap and gates

The project should advance through demonstrable stages. Each stage
should leave behind working code, tests, and documentation.

### Stage 0 --- Repository and engineering foundation

Deliver: - GitHub repository structure. - This handoff document. -
Architecture decision record (ADR) template. - Coding conventions and
contribution workflow. - Initial Unreal project structure. - Local
developer setup instructions.

Exit criteria: - A new collaborator can clone the repository and follow
the documented setup. - Decisions and open questions have a clear
home. - No secrets are committed.

### Stage 1 --- First authoritative multiplayer slice

Deliver: - Unreal client and dedicated server build. - Two or more
clients connect to the dedicated server. - Basic player identity/session
integration, even if initially stubbed. - Basic character data
persistence. - Docker Compose backend environment. - PostgreSQL. -
Minimal ASP.NET Core API. - Structured logging.

Exit criteria: - Two players can connect and interact in a dedicated
server session. - A character can disconnect and reconnect with
persisted basic data. - The server, not the client, owns authoritative
gameplay state. - The environment can be started from documented
instructions.

### Stage 2 --- Persistent character and inventory foundation

Deliver: - Account/character records. - Character progression data
model. - Inventory and item ownership model. - Atomic item-transfer
operation. - Idempotency and audit trail. - Reconnection and recovery
behaviour.

Exit criteria: - Inventory changes survive server restarts. - Duplicate
requests do not duplicate items or currency. - Failed transfers do not
create or destroy value.

### Stage 3 --- First Arrakis gameplay slice

Deliver the deliberately small game slice: - A limited Arrakis test
area. - One usable harvester. - One sandworm gameplay loop. - A small
group of players. - Basic harvesting and resource handling. - Basic
server-side persistence for important outcomes.

Exit criteria: - A small group can complete the core loop repeatedly. -
The server validates important interactions. - Failures and
reconnections do not corrupt persistent state.

### Stage 4 --- Persistent world and social/economic systems

Deliver incrementally: - Houses/clans and membership. - Basic faction
support. - Solaris ledger. - Spice ownership and transactions. - Market
prototype. - Territory model. - Scheduled world simulation.

Do not build the full political economy before the basic transaction and
persistence systems are proven.

### Stage 5 --- Distributed world simulation

Deliver: - Region directory. - Multiple authoritative server
processes. - Region assignment and player routing. - Controlled handoff
prototype. - Server failure/recovery. - Load testing. - Separate duel
server allocation.

Exit criteria: - No duplicate authority during handoff. - Player state
remains consistent after transfer or recovery. - Capacity and
performance are measured, not guessed.

### Stage 6 --- DUNE Command and operations

Deliver: - Authenticated management API. - Admin dashboard. - Role-based
permissions. - Audit history. - Server health and capacity views. -
Player and organisation support tools. - Economic and political
analytics as those systems mature.

### Stage 7 --- Production readiness

Deliver: - Hosting decision based on benchmarks. - Deployment
automation. - Monitoring and alerting. - Backups and restore drills. -
Security review. - Incident and recovery procedures. - Capacity and cost
modelling. - Closed testing and load testing.

------------------------------------------------------------------------

## 9. Repository structure recommendation

The following is a suggested starting layout. Adapt it to the actual
Unreal project and tooling once the repository is created. Do not move
or rename existing project files without checking Unreal project
references and build scripts.

``` text
dune/
├── README.md
├── PROJECT_HANDOFF.md
├── CONTRIBUTING.md
├── LICENSE
├── .gitignore
├── .editorconfig
├── docs/
│   ├── design/
│   │   ├── GAME_VISION.md
│   │   ├── GAMEPLAY_SYSTEMS.md
│   │   ├── OPEN_DESIGN_QUESTIONS.md
│   │   └── GLOSSARY.md
│   ├── architecture/
│   │   ├── SYSTEM_OVERVIEW.md
│   │   ├── SERVICE_BOUNDARIES.md
│   │   ├── DATA_MODEL.md
│   │   ├── API_CONTRACTS.md
│   │   ├── EVENT_CATALOG.md
│   │   ├── SECURITY_MODEL.md
│   │   └── decisions/
│   │       ├── ADR-0001-persistent-universe.md
│   │       └── ADR-0002-initial-technology-stack.md
│   ├── operations/
│   │   ├── LOCAL_DEVELOPMENT.md
│   │   ├── DEPLOYMENT.md
│   │   ├── BACKUPS_AND_RECOVERY.md
│   │   └── MONITORING.md
│   └── plans/
│       ├── ROADMAP.md
│       └── MILESTONES.md
├── game/
│   └── UnrealProject/
├── backend/
│   ├── src/
│   │   ├── Api/
│   │   ├── Identity/
│   │   ├── Characters/
│   │   ├── Inventory/
│   │   ├── Economy/
│   │   ├── Organisations/
│   │   ├── WorldDirectory/
│   │   └── Simulation/
│   └── tests/
├── dashboard/
│   ├── src/
│   └── tests/
├── infrastructure/
│   ├── docker/
│   ├── compose/
│   ├── monitoring/
│   └── scripts/
└── tools/
```

This layout is illustrative. The first repository inspection must
establish what actually exists before creating folders or moving files.

------------------------------------------------------------------------

## 10. Responsibilities of the AI collaborators

All AI collaborators work from the same repository and this handoff.
They are assistants, not independent project owners.

### ChatGPT --- systems architect and technical lead

Primary responsibilities: - Maintain the high-level architecture. -
Define service boundaries and ownership. - Design data models, API
contracts, and event contracts. - Define persistence, transaction, and
consistency rules. - Design world-server orchestration and handoff. -
Define security and operational requirements. - Maintain architecture
decisions and technical documentation. - Review proposed implementation
for architectural consistency. - Break major work into small
implementation tasks with acceptance criteria.

ChatGPT should not claim that code has been integrated, deployed,
load-tested, or verified unless the relevant tool or test output
demonstrates it.

### Claude --- design, implementation partner, and reviewer

Primary responsibilities: - Help expand gameplay design while respecting
the design document's decision labels. - Explore technical alternatives
and explain trade-offs. - Assist with Unreal C++ and backend
implementation. - Review code and architecture for edge cases. - Help
produce prototypes and tests. - Identify design conflicts, exploit
paths, and balance risks.

Claude must not independently replace an approved architecture. If it
recommends a change, it should explain the reason and propose an ADR or
owner decision.

### GitHub Copilot --- coding assistant

Primary responsibilities: - Code completion and implementation within
the existing architecture. - Generate focused classes, functions, tests,
and documentation. - Help debug compiler errors and failing tests. -
Refactor carefully while preserving behaviour. - Follow repository
conventions and nearby patterns.

Copilot should inspect surrounding code before generating changes. It
should not invent missing infrastructure or silently add dependencies.

### Human project owner

The project owner makes final decisions about: - Game vision and feature
priorities. - Gameplay rules and balance. - Which ideas become approved
features. - Major architecture changes and trade-offs. - Budget and
hosting commitments. - Release scope and licensing strategy.

When a decision has significant gameplay, security, financial, or
architectural impact, AI assistants should present options and
consequences rather than pretending the choice is already made.

------------------------------------------------------------------------

## 11. Instructions to every AI assistant

Use the following rules in every task:

### Before changing anything

1.  Inspect the relevant repository files.
2.  Read this document and any more specific relevant specification.
3.  Check the current branch, existing implementation, tests, and
    conventions where tools allow.
4.  Identify whether the task is design, implementation, review, or
    documentation.
5.  State assumptions and identify unresolved requirements.

### While working

1.  Keep changes focused and incremental.
2.  Prefer existing abstractions and dependencies.
3.  Do not add a new framework, service, database, or package without
    explaining why.
4.  Keep game simulation authoritative on the server.
5.  Keep durable economic and inventory operations transactional and
    idempotent.
6.  Version external contracts and persisted formats where appropriate.
7.  Add tests for important behaviour and failure cases.
8.  Do not hardcode secrets, credentials, production endpoints, or
    private keys.
9.  Do not create fake implementations that appear production-ready.
10. If requirements conflict, stop and report the conflict.

### When finishing

Provide: - Summary of what changed. - Files created or modified. -
Important design decisions and assumptions. - Tests run and their actual
results. - Tests not run and why. - Known limitations and risks. - Any
documentation or ADR that needs updating. - The next smallest useful
task.

Never say a task is complete merely because code was generated.
Distinguish "written", "compiled", "unit-tested", "integration-tested",
"load-tested", and "deployed".

------------------------------------------------------------------------

## 12. Coding and quality expectations

These are proposed engineering conventions; adjust them to the actual
repository.

### General

-   Use clear names and small, understandable units.
-   Prefer explicit types and validation.
-   Avoid unnecessary abstraction.
-   Keep configuration separate from code.
-   Use structured logs with correlation IDs for distributed operations.
-   Make errors actionable and avoid swallowing exceptions.
-   Document non-obvious decisions, not every line.

### Unreal Engine

-   Prefer C++ for foundational gameplay/networking systems and
    performance-sensitive systems.
-   Use Blueprints where they improve iteration and are appropriate to
    the project architecture.
-   Keep authority checks explicit.
-   Separate client presentation from server gameplay decisions.
-   Avoid expensive per-frame work where event-driven or lower-frequency
    updates are suitable.
-   Profile replication and CPU/network usage before scaling
    assumptions.
-   Follow Unreal's build and asset conventions; do not casually rename
    reflected types or assets.

### Backend

-   Validate all input at service boundaries.
-   Use asynchronous I/O appropriately.
-   Use database transactions for multi-record economic operations.
-   Use migrations for schema changes.
-   Use idempotency keys for retryable commands.
-   Include correlation IDs in API and event flows.
-   Add unit and integration tests for transaction failure paths.

### Testing

At minimum, consider: - Normal success path. - Invalid input. -
Permission failure. - Duplicate request/retry. - Concurrent requests. -
Service restart. - Database interruption. - Game-server
crash/reconnect. - Stale or conflicting state. - Malicious or impossible
client request.

------------------------------------------------------------------------

## 13. Open decisions register

These questions are intentionally unresolved. AI assistants should help
analyse them and maintain this list, not silently decide them.

### Game design

1.  Does scheduled warfare fully replace the original 60% online
    requirement?
2.  What is the exact new-player protection/level-range rule?
3.  What are the final death and item-loss rules?
4.  Does ghola revival ever apply to official duel deaths?
5.  How do male Bene Gesserit powers work in official duels?
6.  How is the male route balanced against skill-based combat?
7.  What are the Emperor election threshold, process, and eligibility
    rules?
8.  What is the money-creation model and how are CHOAM rewards funded?
9.  What are the final market-location and physical-delivery rules?
10. What are the detailed spice addiction, cure, and ability rules?
11. What are the progression levels, skill trees, and path entry quests?
12. What are the crime, bounty, reputation, and law-enforcement systems?
13. What are the worm, storm, water, and stillsuit systems?
14. What are the weapon, armour, suit, ship, and aircraft classes?
15. What is the monetisation model?

### Technical

1.  What is the target player population for the first public test and
    long-term universe?
2.  What are the expected concurrent players per region and per large
    battle?
3.  Which hosting provider and regions offer the best latency/cost once
    load is known?
4.  What is the exact server process/region topology?
5.  Which Unreal replication approach performs best for the target
    gameplay?
6.  What is the final backend deployment model?
7.  What are the data retention, backup, recovery point, and recovery
    time targets?
8.  What is the account/authentication provider?
9.  What is the build and release pipeline?

Do not block the first prototype on decisions that are not needed yet.
Record them, define safe temporary assumptions, and revisit them at the
appropriate milestone.

------------------------------------------------------------------------

## 14. Intellectual property and release warning

The project is currently described as a Dune game. A public commercial
or public release using Dune's protected universe, names, characters,
settings, designs, or other protected material would require appropriate
permission/licensing from the relevant rights holders.

Do not assume that non-commercial intent, fan-project status, or
AI-generated assets automatically grants permission.

The project owner may later choose to pursue a licence or transform the
project into an original science-fiction universe. This is a strategic
and legal decision, not something an AI assistant should decide
unilaterally.

Keep the technical architecture as independent of specific Dune names
and lore as reasonably practical. This makes it easier to adapt the
project if its IP direction changes.

------------------------------------------------------------------------

## 15. Immediate next actions

The recommended next work sequence is:

1.  Create or inspect the GitHub repository.
2.  Put this document at the repository root as `PROJECT_HANDOFF.md`.
3.  Create a concise `README.md` that links to this handoff and explains
    how to set up the project.
4.  Create the initial ADRs for the persistent-universe approach and
    provisional technology stack.
5.  Confirm local toolchain compatibility with Unreal Engine 5.8.4
    before creating the Unreal project.
6.  Define the first minimal backend API and character persistence
    model.
7.  Build the first dedicated-server test in which two players connect
    and basic character data survives a reconnect.
8.  Only after that foundation works, expand towards the
    one-harvester/one-worm playable slice.

### First task for Copilot

"Inspect this repository and read `PROJECT_HANDOFF.md`. Do not make
large changes yet. Report the current project structure, the Unreal
Engine 5.8.4 decision and project/build status, available backend code,
missing foundation pieces, and the smallest safe sequence of tasks to
reach Stage 1. Do not invent files or claim tests passed unless you run
them."

### First task for Claude

"Read `PROJECT_HANDOFF.md` and review the project vision and proposed
architecture. Identify contradictions, missing technical decisions,
risks, and any architecture choices that should be validated before
implementation. Preserve the distinction between DECIDED, PREFERRED,
IDEA, PROPOSED, OPEN, and DEFERRED. Return a prioritised review; do not
replace the architecture without explaining the trade-offs."

------------------------------------------------------------------------

## 16. Final principle

Build the smallest working version of the right long-term architecture.

The ambition is a living, persistent universe with player-driven
economics, politics, organisations, warfare, and exploration. The way to
reach that ambition is not to build every system at once. It is to
establish trustworthy server authority, persistence, transactions, and
development practices first, then expand the universe through tested
stages.

**If an AI assistant is unsure whether something is a decision or an
idea, it must treat it as an idea and ask.**

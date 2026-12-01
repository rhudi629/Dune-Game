# ADR-001: Unreal Engine Version and Initial Game Development Direction

- **Date:** 2026-12-01
- **Decision label:** DECIDED
- **Owner approval:** Approved for Stage 0.1
- **Related documents:** `PROJECT_HANDOFF.md`, `CONTRIBUTING.md`

## Context

The repository is at the foundation stage and does not yet contain an Unreal project. A specific engine baseline is needed before project setup and compatibility work can begin. The project also needs an initial gameplay networking direction while keeping detailed gameplay and distributed-world design open.

## Options considered

1. **Unreal Engine 5.8.4** — selected for its large-world capabilities, dedicated-server support, C++ development workflow, and long-term extensibility.
2. **Another Unreal Engine version or a different engine** — not selected. This decision does not claim that alternatives were exhaustively benchmarked.

## Decision or open question

The project will use **Unreal Engine 5.8.4**, with **C++ as the primary development language**. **Blueprints are supported as a complementary development tool**.

The initial gameplay networking architecture will use an **authoritative dedicated server**. The initial target is **desktop PC**.

Future engine versions will be evaluated deliberately, and compatibility will be tested before upgrading. Experimental engine features and plugins are not automatically approved for production use.

This decision establishes the engine version and initial development direction only. It does not settle unresolved gameplay rules or detailed architecture choices, including player and battle capacity, world/region topology, replication strategy, backend deployment, hosting, or the final game systems. Those remain open or proposed in `PROJECT_HANDOFF.md` until separately decided.

## Consequences

- New Unreal project work should target UE 5.8.4; this ADR does not create or imply an existing `.uproject`.
- C++ is the foundation for gameplay and networking code, while Blueprints may complement it where appropriate.
- The dedicated-server model makes server authority the baseline for consequential gameplay outcomes.
- Engine upgrades require a deliberate compatibility evaluation; experimental features or plugins require separate production approval.
- Revisit this decision if compatibility, support, or project requirements materially change.

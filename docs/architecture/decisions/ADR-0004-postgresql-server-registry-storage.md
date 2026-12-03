# ADR-0004: PostgreSQL persistence for the Server Registry

- **Status:** Accepted for the first persistent registry implementation.
- **Date:** 2026-12-03

## Context

The Server Registry prototype stores server metadata and per-process token hashes in memory. This is insufficient for a persistent-world control plane because API restarts erase registry records and prevent processes from resuming authenticated heartbeats.

The backend targets .NET 10 and is intentionally a modular monolith. The registry requires a small, well-defined set of transactional reads and writes; a full ORM and broad repository framework would add complexity before the domain model is settled.

## Decision

1. Use PostgreSQL as the durable store for registry process records.
2. Use Npgsql 10.0.4 directly from the Infrastructure layer rather than adding an ORM at this stage.
3. Keep SQL migrations versioned, embedded in the Infrastructure assembly, tracked in the database and applied at API startup under a PostgreSQL advisory lock.
4. Fail API startup if PostgreSQL is unavailable or a migration fails. Do not silently fall back to memory.
5. Store only SHA-256 hashes of high-entropy per-process bearer tokens.
6. Run PostgreSQL 18.7 locally using Docker Compose, with the port bound to loopback and data stored in a named volume.

## Consequences

### Positive

- Registry entries and token hashes survive API restarts.
- SQL constraints protect key invariants at the persistence boundary.
- Explicit SQL makes locking and transaction boundaries visible.
- Migration history provides a controlled path for schema evolution.
- No separate database server installation is required for the local development path when Docker Desktop is available.

### Trade-offs

- SQL and row mapping are maintained manually in Infrastructure.
- Migrations require discipline and forward/backward compatibility planning.
- Local development now requires PostgreSQL to be running before the API starts.
- The current shared bootstrap key and process-token model are not production workload identity.
- Durable heartbeats do not yet constitute durable server ownership leases; fencing tokens are still required before player routing and cross-server handoffs.

## Revisit when

Reconsider the persistence abstraction when multiple bounded contexts need richer querying, complex aggregate persistence, or a clear reduction in maintenance cost from an ORM. Do not introduce one solely for novelty.

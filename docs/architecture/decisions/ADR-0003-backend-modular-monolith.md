# ADR-0003: Initial backend as a modular monolith

- **Status:** Proposed — awaiting project-owner review
- **Date:** 3 December 2026
- **Context:** DUNE needs control-plane APIs, server registry, player sessions, durable domains and background world services. The project is at the foundation stage and does not yet have a production backend.

## Decision proposal

Start with one ASP.NET Core API host organized into Domain, Application and Infrastructure projects. Keep business areas as modules inside that solution. Add a separate worker host or split a module into a service only when a concrete workload or operational requirement justifies it.

## Reasons

- Establishes enforceable dependency direction without immediate distributed-systems overhead.
- Keeps local development and debugging manageable for a solo developer.
- Allows modules to be extracted later if their scaling, security or availability requirements diverge.
- Fits the blueprint's principle: modular first, distributed when justified.

## Consequences

- The initial API deployment is one operational unit.
- Module boundaries must be enforced by code review and tests; folders alone do not guarantee isolation.
- A failure in the API host can affect all HTTP modules hosted in that process, so the durable state must remain outside process memory.
- Background jobs may need a separate host later; do not run long-lived simulation work inside request handlers.

## Revisit when

A module needs independent scaling/deployment, a stronger fault-isolation boundary, a distinct security boundary, or an independently operated workload.

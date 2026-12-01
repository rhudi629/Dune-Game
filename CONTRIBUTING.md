# Contributing

The project is at its repository-foundation stage. Keep contributions small, explain their purpose, and do not add frameworks, dependencies, services, or infrastructure before the relevant need and decisions are clear.

## Before changing files

1. Read `PROJECT_HANDOFF.md` and the most relevant project documents.
2. Inspect the current repository and follow existing conventions; do not assume an illustrative folder or technology is already implemented.
3. Keep the decision labels **DECIDED**, **PREFERRED**, **IDEA**, **PROPOSED**, **OPEN**, and **DEFERRED** distinct. An idea or proposal is not an approved requirement.
4. If requirements conflict or an important decision is unresolved, document the issue and ask the project owner rather than silently choosing.

## Changes and checks

- Prefer focused changes that support the current stage and leave later options open.
- Keep secrets, credentials, and private endpoints out of source control.
- Follow the root `.editorconfig` and `.gitattributes`; keep generated outputs and local settings out of commits, but do not exclude Unreal source-controlled assets or project files.
- Keep `.env.example` free of secrets; never commit actual environment files or credentials.
- Record approved architecture decisions in `docs/architecture/decisions/` using the ADR template.
- Add tests with implementation when runnable behavior is introduced; do not add placeholder tests that cannot run.
- Run the checks appropriate to the files changed and report what ran, what passed, and what could not be run.
- Update the relevant documentation when an approved decision or workflow changes.

## Current scaffold

The folder landing pages describe intended areas, not existing implementations. Unreal Engine 5.8.4 is selected in [ADR-001](docs/architecture/decisions/ADR-001-unreal-engine-version.md); frameworks, dependencies, hosting provider, and deployment approach have not been selected. See [the local development guide](docs/operations/LOCAL_DEVELOPMENT.md) for what is currently runnable.

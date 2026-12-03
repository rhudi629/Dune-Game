# Infrastructure

Contains external-system adapters. The Server Registry uses PostgreSQL through Npgsql, with parameterized SQL and embedded ordered migrations. `InMemoryServerRegistry` remains available only as a test adapter; the API registers `PostgresServerRegistry` and has no in-memory fallback.

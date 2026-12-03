# Infrastructure layer

This layer implements Application interfaces using storage, messaging, hosting-provider APIs and process adapters.

Current adapter:

- `InMemoryServerRegistry` — a development-only Server Registry implementation. It keeps server records and access-token hashes in process memory; API restart clears them.

No database provider, ORM, cache or message-broker package is added yet. PostgreSQL and durable leases must be designed before this registry is used beyond local development.

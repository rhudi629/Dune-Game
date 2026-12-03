# Server Registry persistence adapter

`PostgresServerRegistry` is the API's durable registry adapter. It stores server records and token hashes in PostgreSQL, uses a row lock for authenticated heartbeat updates, and uses a set-based update for stale heartbeat expiry. `InMemoryServerRegistry` is retained only as a test/development adapter and is not registered by the API host.

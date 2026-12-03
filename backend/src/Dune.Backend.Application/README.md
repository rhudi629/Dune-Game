# Application layer

This layer defines registry use-case contracts and the abstractions required by Domain and Infrastructure.

Implemented first use cases:

1. Register a server process and issue a per-process credential.
2. Record an authenticated heartbeat.
3. Mark servers stale after their heartbeat lease expires.

The API owns HTTP-specific request validation and authentication of the bootstrap header. The infrastructure adapter owns in-memory storage and secure token generation/hash storage. Domain owns the server process state and readiness/routability rules.

Future work includes query/administrative use cases, registration idempotency, durable leases, and PostgreSQL persistence. Do not place HTTP types here, and do not add SQL, Redis, NATS or process-launching code until the associated use case is designed.

# Server Registry application module

The application contract currently supports:

- Registering a trusted dedicated-server process.
- Returning a server ID and one-time per-process access token.
- Recording authenticated health/readiness/capacity heartbeats.
- Marking servers stale after a configured heartbeat timeout.

HTTP transport and bootstrap-secret verification live in the API host. The in-memory implementation is an Infrastructure adapter for development only; it is not durable and must not be used as the production registry.

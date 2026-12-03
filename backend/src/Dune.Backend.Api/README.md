# Dune.Backend.Api

ASP.NET Core minimal API host. On startup it applies pending PostgreSQL migrations, then exposes API liveness/readiness, server registration and server heartbeat endpoints. PostgreSQL is mandatory; the API does not fall back to in-memory registry storage.

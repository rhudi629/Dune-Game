# Backend tests

`Dune.Backend.Tests` contains PostgreSQL integration tests for registry persistence and lifecycle behavior. It starts an isolated PostgreSQL 18.7 container through Testcontainers and applies the same embedded migrations as the API, so Docker Desktop must be available when running the suite.

Run the backend checks from `backend`:

```powershell
dotnet restore
dotnet build
dotnet test
```

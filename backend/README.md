# DUNE Backend

Initial backend implementation for the DUNE project. This remains a **modular monolith**: one ASP.NET Core API host with Domain, Application and Infrastructure boundaries.

## Current status

- Target framework: .NET 10 (`net10.0`).
- API host: ASP.NET Core minimal API.
- Implemented: `GET /health/live`.
- Implemented prototype: authenticated server registration and per-process authenticated heartbeats.
- Registry storage: in-memory development adapter only. All server records and token hashes disappear when the API restarts.
- Not implemented: PostgreSQL persistence, server listing/admin endpoints, durable leases, token rotation/revocation, player sessions, region allocation, Redis, event broker or deployment automation.

## Requirements

Install the .NET 10 SDK on the development machine.

## Build and run (PowerShell)

From the repository root:

```powershell
Set-Location .ackend
dotnet restore .\Dune.Backend.sln
dotnet build .\Dune.Backend.sln --no-restore
```

Create a temporary bootstrap secret in the same PowerShell window that will run the API:

```powershell
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$secretBytes = New-Object byte[] 32
$rng.GetBytes($secretBytes)
$rng.Dispose()
$env:ServerRegistry__BootstrapKey = [Convert]::ToBase64String($secretBytes)
Write-Host "Copy this temporary key into the test-client PowerShell window:" $env:ServerRegistry__BootstrapKey
```

Run the API:

```powershell
dotnet run --project .\src\Dune.Backend.Api\Dune.Backend.Api.csproj
```

The launch profile uses `http://localhost:5080`. The environment variable is scoped to that PowerShell process and is not written to the repository. Do not use this shared bootstrap secret over an untrusted network. Production registration must use a hardened machine/workload identity flow over TLS.

## Server Registry prototype

### Register a server

In a second PowerShell window, set the bootstrap key copied from the API window:

```powershell
$bootstrapKey = 'PASTE-TEMPORARY-KEY-HERE'
$headers = @{ 'X-Dune-Bootstrap-Key' = $bootstrapKey }
$registrationBody = @{
    serverType = 'PersistentWorld'
    regionId = 'arrakis-local'
    buildVersion = 'dev-0.1'
    maxPlayers = 40
    capabilities = @('movement', 'combat', 'harvester')
} | ConvertTo-Json

$registration = Invoke-RestMethod `
    -Method Post `
    -Uri 'http://localhost:5080/api/v1/servers/register' `
    -Headers $headers `
    -ContentType 'application/json' `
    -Body $registrationBody

$registration
```

The response contains a backend-assigned `serverId` and a random `accessToken`. Treat the access token like a password: keep it private. It is returned only during registration; the registry stores only its hash.

### Send a heartbeat

```powershell
$heartbeatHeaders = @{ Authorization = "Bearer $($registration.accessToken)" }
$heartbeatBody = @{
    health = 'Healthy'
    isReady = $true
    currentPlayers = 3
} | ConvertTo-Json

Invoke-RestMethod `
    -Method Post `
    -Uri "http://localhost:5080/api/v1/servers/$($registration.serverId)/heartbeat" `
    -Headers $heartbeatHeaders `
    -ContentType 'application/json' `
    -Body $heartbeatBody
```

A successful heartbeat should report `lifecycleState = Ready`, `availableSlots = 37`, `canAcceptPlayers = true`, and `isStale = false` for the example above.

The server reports process health and readiness; the control plane derives the lifecycle state. A server can become Ready only when it reports both `health = Healthy` and `isReady = true`. It is not routable when degraded, unhealthy, stale, not ready, or full.

### Run the smoke tests

With the API running, open a second PowerShell window, copy the temporary bootstrap key from the API window into `$env:ServerRegistry__BootstrapKey`, then run:

```powershell
Set-Location D:\DUNE GAME
.\scripts\Test-ServerRegistry.ps1
```

The script checks that an incorrect bootstrap key and a missing per-server token are rejected, that a valid registration/heartbeat succeeds, and that a player count above capacity is rejected.

### Settings

| Setting | Default | Meaning |
|---|---:|---|
| `ServerRegistry:HeartbeatIntervalSeconds` | 15 | Expected server heartbeat interval; allowed range 5-120 seconds |
| `ServerRegistry:StaleAfterSeconds` | 45 | Time without a heartbeat before the monitor marks a server Unhealthy; must be at least twice the heartbeat interval |
| `ServerRegistry:BootstrapKey` | Not set | Shared registration secret; must contain at least 32 UTF-8 bytes and should be supplied through an environment variable or secret manager |

### Endpoints

| Method | Path | Authentication | Purpose |
|---|---|---|---|
| `GET` | `/health/live` | None | API process liveness |
| `POST` | `/api/v1/servers/register` | `X-Dune-Bootstrap-Key` | Register a new server process and issue its token |
| `POST` | `/api/v1/servers/{serverId}/heartbeat` | `Authorization: Bearer <token>` | Update health, readiness and player counts |

There is intentionally no unauthenticated endpoint to list servers or retrieve registry details. An authenticated administrative API will be designed separately.

## Architecture and development rules

1. Keep one deployable backend until evidence justifies splitting it.
2. Keep domain rules out of HTTP handlers and persistence adapters.
3. Do not treat in-memory server records as persistent world state.
4. Do not commit bootstrap secrets, access tokens, or other credentials.
5. Add PostgreSQL persistence and durable server leases before relying on this registry beyond local development.
6. Production server registration needs TLS and a stronger workload identity / credential issuance process than a shared bootstrap secret.

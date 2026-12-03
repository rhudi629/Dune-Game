param(
    [string]$BaseUrl = 'http://localhost:5080'
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($env:ServerRegistry__BootstrapKey)) {
    throw 'Set $env:ServerRegistry__BootstrapKey in this PowerShell window to the same temporary key used by the API process.'
}

function Assert-HttpStatus {
    param(
        [Parameter(Mandatory = $true)] [scriptblock]$Action,
        [Parameter(Mandatory = $true)] [int]$ExpectedStatus,
        [Parameter(Mandatory = $true)] [string]$Description
    )

    try {
        $null = & $Action
    }
    catch {
        $response = $_.Exception.Response
        if ($null -ne $response -and $null -ne $response.StatusCode) {
            $actualStatus = [int]$response.StatusCode
            if ($actualStatus -eq $ExpectedStatus) {
                Write-Host "PASS: $Description (HTTP $actualStatus)" -ForegroundColor Green
                return
            }
            throw "$Description expected HTTP $ExpectedStatus but received HTTP $actualStatus."
        }
        throw
    }

    throw "$Description expected HTTP $ExpectedStatus but the request succeeded."
}

Write-Host "Testing DUNE Server Registry at $BaseUrl" -ForegroundColor Cyan

$validHeaders = @{ 'X-Dune-Bootstrap-Key' = $env:ServerRegistry__BootstrapKey }
$wrongHeaders = @{ 'X-Dune-Bootstrap-Key' = 'definitely-not-the-bootstrap-key' }
$registrationBody = @{
    serverType = 'PersistentWorld'
    regionId = 'arrakis-local'
    buildVersion = 'dev-0.1'
    maxPlayers = 8
    capabilities = @('movement', 'combat', 'harvester')
} | ConvertTo-Json

Assert-HttpStatus -ExpectedStatus 401 -Description 'Reject wrong bootstrap key' -Action {
    Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/v1/servers/register" -Headers $wrongHeaders -ContentType 'application/json' -Body $registrationBody
}

$registration = Invoke-RestMethod `
    -Method Post `
    -Uri "$BaseUrl/api/v1/servers/register" `
    -Headers $validHeaders `
    -ContentType 'application/json' `
    -Body $registrationBody

if ([string]::IsNullOrWhiteSpace($registration.serverId) -or [string]::IsNullOrWhiteSpace($registration.accessToken)) {
    throw 'Registration response did not contain both serverId and accessToken.'
}
Write-Host "PASS: Register server (assigned ID $($registration.serverId))" -ForegroundColor Green

$heartbeatBody = @{
    health = 'Healthy'
    isReady = $true
    currentPlayers = 3
} | ConvertTo-Json

Assert-HttpStatus -ExpectedStatus 401 -Description 'Reject missing per-server token' -Action {
    Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/v1/servers/$($registration.serverId)/heartbeat" -ContentType 'application/json' -Body $heartbeatBody
}

$heartbeatHeaders = @{ Authorization = "Bearer $($registration.accessToken)" }
$heartbeat = Invoke-RestMethod `
    -Method Post `
    -Uri "$BaseUrl/api/v1/servers/$($registration.serverId)/heartbeat" `
    -Headers $heartbeatHeaders `
    -ContentType 'application/json' `
    -Body $heartbeatBody

if ($heartbeat.lifecycleState -ne 'Ready' -or $heartbeat.canAcceptPlayers -ne $true -or $heartbeat.availableSlots -ne 5) {
    throw "Heartbeat returned unexpected state: $($heartbeat | ConvertTo-Json -Compress)"
}
Write-Host 'PASS: Healthy, ready heartbeat updates server state and capacity' -ForegroundColor Green

$overCapacityBody = @{
    health = 'Healthy'
    isReady = $true
    currentPlayers = 9
} | ConvertTo-Json

Assert-HttpStatus -ExpectedStatus 400 -Description 'Reject player count above registered capacity' -Action {
    Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/v1/servers/$($registration.serverId)/heartbeat" -Headers $heartbeatHeaders -ContentType 'application/json' -Body $overCapacityBody
}

Write-Host ''
Write-Host 'All Server Registry smoke tests passed.' -ForegroundColor Green
Write-Host "Server ID: $($registration.serverId)"
Write-Host 'The registry is in-memory: restarting the API removes this test server record.' -ForegroundColor Yellow

param(
    [string]$BaseUrl = 'http://localhost:5080',
    [ValidateSet('Smoke', 'VerifyPersistence')]
    [string]$Phase = 'Smoke'
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($env:ServerRegistry__BootstrapKey)) {
    throw 'Set $env:ServerRegistry__BootstrapKey in this PowerShell window to the same temporary key used by the API process.'
}

$statePath = Join-Path $env:TEMP 'DUNE-ServerRegistry-Persistence-Test.json'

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

function Send-HealthyHeartbeat {
    param(
        [Parameter(Mandatory = $true)] [string]$ServerId,
        [Parameter(Mandatory = $true)] [string]$AccessToken
    )

    $body = @{
        health = 'Healthy'
        isReady = $true
        currentPlayers = 3
    } | ConvertTo-Json
    $headers = @{ Authorization = "Bearer $AccessToken" }

    Invoke-RestMethod `
        -Method Post `
        -Uri "$BaseUrl/api/v1/servers/$ServerId/heartbeat" `
        -Headers $headers `
        -ContentType 'application/json' `
        -Body $body
}

Write-Host "Testing DUNE Server Registry ($Phase) at $BaseUrl" -ForegroundColor Cyan

if ($Phase -eq 'VerifyPersistence') {
    if (-not (Test-Path $statePath)) {
        throw "Persistence test state was not found at '$statePath'. Run the default Smoke phase first."
    }

    $savedState = Get-Content $statePath -Raw | ConvertFrom-Json
    $heartbeat = Send-HealthyHeartbeat -ServerId $savedState.ServerId -AccessToken $savedState.AccessToken

    if ($heartbeat.lifecycleState -ne 'Ready' -or $heartbeat.canAcceptPlayers -ne $true -or $heartbeat.availableSlots -ne 5) {
        throw "Persisted server returned unexpected state: $($heartbeat | ConvertTo-Json -Compress)"
    }

    Remove-Item $statePath -Force
    Write-Host 'PASS: Previously registered server and its token survived an API restart.' -ForegroundColor Green
    Write-Host 'Persistence verification passed; the temporary test credential file was deleted.' -ForegroundColor Green
    return
}

$ready = Invoke-RestMethod -Method Get -Uri "$BaseUrl/health/ready"
if ($ready.status -ne 'ready' -or $ready.database -ne 'connected') {
    throw 'The API readiness endpoint did not confirm PostgreSQL connectivity.'
}
Write-Host 'PASS: API readiness confirms PostgreSQL is connected' -ForegroundColor Green

$validHeaders = @{ 'X-Dune-Bootstrap-Key' = $env:ServerRegistry__BootstrapKey }
$wrongHeaders = @{ 'X-Dune-Bootstrap-Key' = 'definitely-not-the-bootstrap-key' }
$registrationBody = @{
    serverType = 'PersistentWorld'
    regionId = 'arrakis-local'
    buildVersion = 'dev-0.3'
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

# Keep a short-lived local test credential so the next phase can prove the DB survives API restart.
[pscustomobject]@{
    ServerId = $registration.serverId
    AccessToken = $registration.accessToken
} | ConvertTo-Json | Set-Content -Path $statePath -Encoding utf8

Write-Host ''
Write-Host 'All Server Registry smoke tests passed.' -ForegroundColor Green
Write-Host "Server ID: $($registration.serverId)"
Write-Host 'NEXT: Stop the API with Ctrl+C, start it again, then run:' -ForegroundColor Yellow
Write-Host '.\scripts\Test-ServerRegistry.ps1 -Phase VerifyPersistence' -ForegroundColor Yellow
Write-Host "A temporary token file exists at $statePath and will be deleted by the verification phase." -ForegroundColor Yellow

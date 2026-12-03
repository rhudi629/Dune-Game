$ErrorActionPreference = 'Stop'

if (-not (Test-Path 'docker-compose.yml')) {
    throw 'Run this script from the DUNE repository root (the folder containing docker-compose.yml).'
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'Docker was not found. Install and start Docker Desktop, then reopen PowerShell.'
}

docker compose version | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw 'Docker Compose is unavailable. Check that Docker Desktop is running and Compose v2 is installed.'
}

$envPath = Join-Path (Get-Location) 'backend/.env'
if (-not (Test-Path $envPath)) {
    $randomBytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($randomBytes)
    $rng.Dispose()
    $password = [BitConverter]::ToString($randomBytes).Replace('-', '')
    "POSTGRES_PASSWORD=$password" | Set-Content -Path $envPath -Encoding ascii -NoNewline
    Write-Host 'Created backend/.env with a new random local database password.' -ForegroundColor Green
}

$envLine = Get-Content $envPath | Where-Object { $_ -match '^POSTGRES_PASSWORD=.+$' } | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($envLine)) {
    throw 'backend/.env must contain POSTGRES_PASSWORD= with a non-empty value.'
}

Write-Host 'Starting the local PostgreSQL container...' -ForegroundColor Cyan
docker compose up -d postgres
if ($LASTEXITCODE -ne 0) {
    throw 'Docker Compose could not start PostgreSQL. Review the Docker Desktop output.'
}

Write-Host 'Waiting for PostgreSQL readiness...' -ForegroundColor Cyan
$ready = $false
for ($attempt = 1; $attempt -le 30; $attempt++) {
    docker compose exec -T postgres pg_isready -U dune_backend -d dune_backend *> $null
    if ($LASTEXITCODE -eq 0) {
        $ready = $true
        break
    }
    Start-Sleep -Seconds 2
}

if (-not $ready) {
    throw 'PostgreSQL did not become ready. Run: docker compose logs postgres'
}

Write-Host 'PostgreSQL is running and accepting connections on localhost:5432.' -ForegroundColor Green
Write-Host 'The password is stored in ignored backend/.env. Do not commit that file.' -ForegroundColor Yellow

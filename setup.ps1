<#
.SYNOPSIS
    One-command team setup for the WalletApp API backend (Windows).

.DESCRIPTION
    Full bring-up: prereq checks, .env bootstrap, `docker compose up -d --build`,
    wait for /health/ready, print the URLs. Idempotent — safe to re-run. Never
    overwrites an existing .env, and `docker compose up -d` is a no-op for
    already-running/up-to-date services.

.PARAMETER Team
    Documented primary invocation. Currently equivalent to running the script
    with no switches — both perform the same full bring-up.

.EXAMPLE
    pwsh ./setup.ps1 -Team
#>

[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [switch]$Team
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ApiHealthUrl = 'http://localhost:18080/health/ready'
$ApiUrl = 'http://localhost:18080'
$ScalarUrl = 'http://localhost:18080/scalar'
$PollIntervalSeconds = 5
$PollTimeoutSeconds = 180

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $ScriptDir

function Write-Info {
    param([string]$Message)
    Write-Host $Message
}

function Write-Err {
    param([string]$Message)
    Write-Host "Error: $Message" -ForegroundColor Red
}

Write-Info "==> Checking prerequisites..."

$dockerCmd = Get-Command docker -ErrorAction SilentlyContinue
if (-not $dockerCmd) {
    Write-Err "docker is not installed or not on PATH. Install Docker Desktop: https://www.docker.com/products/docker-desktop/"
    exit 1
}

try {
    docker info *> $null
    if (-not $?) {
        throw "docker info failed"
    }
}
catch {
    Write-Err "Docker daemon is not reachable. Start Docker Desktop and try again."
    exit 1
}

try {
    docker compose version *> $null
    if (-not $?) {
        throw "docker compose not available"
    }
}
catch {
    Write-Err "'docker compose' (v2 plugin) is not available. Update Docker Desktop / install the compose plugin."
    exit 1
}

Write-Info "==> Prerequisites OK (docker + docker compose found, daemon reachable)."

$envPath = Join-Path $ScriptDir '.env'
$envExamplePath = Join-Path $ScriptDir '.env.example'

if (-not (Test-Path $envPath)) {
    if (-not (Test-Path $envExamplePath)) {
        Write-Err ".env.example not found next to setup.ps1 -- cannot bootstrap .env."
        exit 1
    }
    if ($PSCmdlet.ShouldProcess($envPath, "Create from .env.example")) {
        Copy-Item -Path $envExamplePath -Destination $envPath
        Write-Info "==> Created .env from .env.example."
        Write-Info "    Fill in real PayPal sandbox credentials in .env for PayPal features to work."
        Write-Info "    (The stack will still boot healthy with the placeholder defaults.)"
    }
}
else {
    Write-Info "==> .env already exists, leaving it untouched."
}

Write-Info "==> Building and starting the stack (docker compose up -d --build)..."
docker compose up -d --build
if ($LASTEXITCODE -ne 0) {
    Write-Err "docker compose up failed (exit code $LASTEXITCODE)."
    exit $LASTEXITCODE
}

Write-Info "==> Waiting for API readiness at $ApiHealthUrl (timeout ${PollTimeoutSeconds}s)..."
$elapsed = 0
$ready = $false

while ($elapsed -lt $PollTimeoutSeconds) {
    $statusCode = $null
    try {
        $response = Invoke-WebRequest -Uri $ApiHealthUrl -UseBasicParsing -TimeoutSec 5
        $statusCode = [int]$response.StatusCode
    }
    catch {
        if ($_.Exception.Response) {
            try { $statusCode = [int]$_.Exception.Response.StatusCode } catch { $statusCode = $null }
        }
    }

    if ($statusCode -eq 200) {
        $ready = $true
        break
    }

    Start-Sleep -Seconds $PollIntervalSeconds
    $elapsed += $PollIntervalSeconds
    $lastStatus = if ($statusCode) { $statusCode } else { 'none' }
    Write-Info "    ...still waiting (${elapsed}s elapsed, last status: $lastStatus)"
}

if (-not $ready) {
    Write-Err "API did not become ready within ${PollTimeoutSeconds}s."
    Write-Err "Check the logs with: docker compose logs -f api"
    exit 1
}

Write-Info ""
Write-Info "==> WalletApp API is up and healthy."
Write-Info "    API:      $ApiUrl"
Write-Info "    Scalar:   $ScalarUrl"
Write-Info "    Health:   $ApiHealthUrl"

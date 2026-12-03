param(
    [switch]$SkipComposer
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$sampleRoot = Split-Path -Parent $PSScriptRoot

function Assert-Command {
    param(
        [Parameter(Mandatory)]
        [string]$Name,
        [Parameter(Mandatory)]
        [string]$InstallHint
    )

    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        throw "$Name was not found. $InstallHint"
    }
}

Assert-Command "dotnet" "Install a .NET SDK that satisfies global.json."
Assert-Command "aspire" "Install Aspire CLI 17.0.0 stable."
Assert-Command "node" "Install Node.js 22 LTS."
Assert-Command "npm" "Install Node.js 22 LTS."
Assert-Command "python" "Install Python 3.12."
Assert-Command "podman" "Install Podman Desktop and start its machine."

Push-Location $sampleRoot
try {
    Write-Host "== Versions =="
    dotnet --version
    aspire --version
    node --version
    & npm.cmd --version
    python --version
    podman --version

    Write-Host "`n== .NET restore =="
    dotnet restore ".\AppHost\AspirePolyglot.AppHost.csproj"
    dotnet restore ".\tests\IntegrationTests\AspirePolyglot.IntegrationTests.csproj"

    Write-Host "`n== Node.js dependencies =="
    Push-Location ".\frontend"
    try {
        & npm.cmd ci --no-audit --no-fund
    }
    finally {
        Pop-Location
    }

    Write-Host "`n== Python virtual environment =="
    $pythonDirectory = Join-Path $sampleRoot "python-api"
    $venvDirectory = Join-Path $pythonDirectory ".venv"
    $venvPython = Join-Path $venvDirectory "Scripts\python.exe"
    if (-not (Test-Path $venvPython)) {
        python -m venv $venvDirectory
    }
    & $venvPython -m pip install --disable-pip-version-check `
        --requirement (Join-Path $pythonDirectory "requirements.txt") `
        --requirement (Join-Path $pythonDirectory "requirements-dev.txt")

    Write-Host "`n== Podman Compose provider =="
    python -m pip install --user --disable-pip-version-check podman-compose==1.6.0

    if (-not $SkipComposer) {
        Write-Host "`n== PHP dependencies in Composer container =="
        $phpDirectory = (Resolve-Path ".\php-legacy").Path
        podman run --rm `
            --volume "${phpDirectory}:/app" `
            docker.io/library/composer@sha256:00c34bf107ea859ce808b598ac1edad6ad3879136fc4425c8c8ab3cfb45b1b83 `
            install --no-interaction --no-progress
    }

    Write-Host "`n== Compose secrets =="
    & ".\compose\setup-secrets.ps1"

    Write-Host "`nLocal development is ready."
    Write-Host "Run: powershell -File .\scripts\dev.ps1"
}
finally {
    Pop-Location
}

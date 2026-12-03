param(
    [switch]$Integration
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$sampleRoot = Split-Path -Parent $PSScriptRoot

Push-Location $sampleRoot
try {
    Write-Host "== .NET =="
    dotnet format ".\AppHost\AspirePolyglot.AppHost.csproj" --verify-no-changes
    dotnet format ".\dotnet-api\DotnetApi.csproj" --verify-no-changes
    dotnet build ".\AppHost\AspirePolyglot.AppHost.csproj" --nologo
    dotnet build ".\dotnet-api\DotnetApi.csproj" --nologo --no-restore

    Write-Host "`n== TypeScript =="
    Push-Location ".\frontend"
    try {
        & npm.cmd run typecheck
        & npm.cmd run build
        & npm.cmd test
    }
    finally {
        Pop-Location
    }

    Write-Host "`n== Python =="
    & ".\python-api\.venv\Scripts\ruff.exe" check ".\python-api"
    & ".\python-api\.venv\Scripts\ruff.exe" format --check ".\python-api"
    & ".\python-api\.venv\Scripts\pytest.exe" -q ".\python-api"

    Write-Host "`n== Go in container =="
    $goDirectory = (Resolve-Path ".\go-api").Path
    $unformatted = podman run --rm `
        --volume "${goDirectory}:/src" `
        --workdir /src `
        docker.io/library/golang@sha256:70bd7ddea8b6cbe5d6943cde279d6b67feb10cc924fb9100d1d8757c1575b280 `
        gofmt -l .
    if ($unformatted) {
        throw "Go files require gofmt:`n$unformatted"
    }
    podman run --rm `
        --volume "${goDirectory}:/src" `
        --workdir /src `
        docker.io/library/golang@sha256:70bd7ddea8b6cbe5d6943cde279d6b67feb10cc924fb9100d1d8757c1575b280 `
        sh -c 'go test ./... && go build ./...'

    Write-Host "`n== PHP in container =="
    $phpDirectory = (Resolve-Path ".\php-legacy").Path
    podman run --rm `
        --volume "${phpDirectory}:/app" `
        docker.io/library/composer@sha256:00c34bf107ea859ce808b598ac1edad6ad3879136fc4425c8c8ab3cfb45b1b83 `
        sh -c 'find public src tests -name "*.php" -print0 | xargs -0 -n1 php -l && vendor/bin/phpunit --configuration phpunit.xml'

    Write-Host "`n== Compose configuration =="
    $podmanCompose = Get-Command podman-compose -ErrorAction SilentlyContinue
    if (-not $podmanCompose) {
        $userScripts = python -c "import sysconfig; print(sysconfig.get_path('scripts', scheme='nt_user'))"
        $candidate = Join-Path $userScripts "podman-compose.exe"
        if (-not (Test-Path $candidate)) {
            throw "podman-compose was not found. Run scripts/bootstrap.ps1 first."
        }
        $podmanCompose = $candidate
    }
    & $podmanCompose -f ".\compose\compose.yaml" config | Out-Null

    if ($Integration) {
        Write-Host "`n== Aspire integration test =="
        dotnet test ".\tests\IntegrationTests\AspirePolyglot.IntegrationTests.csproj" --nologo
    }
    else {
        Write-Host "`nSkipped the AppHost integration test. Add -Integration to run it."
    }
}
finally {
    Pop-Location
}

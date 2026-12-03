$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$sampleRoot = Split-Path -Parent $PSScriptRoot
$appHost = Join-Path $sampleRoot "AppHost\AspirePolyglot.AppHost.csproj"

Write-Host "Starting the Aspire polyglot AppHost with temporary data volumes."
Write-Host "Open the Aspire Dashboard URL printed by the CLI."

& aspire run `
    --apphost $appHost `
    -- UseVolumes=false

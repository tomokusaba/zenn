[CmdletBinding()]
param(
  [ValidateSet('one', 'two')]
  [string]$Passes = 'two'
)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = Join-Path $root "results/$stamp"
New-Item -ItemType Directory -Path $results -Force | Out-Null

dotnet publish (Join-Path $root 'src/Legacy/LegacyMicrobenchmark.csproj') `
  -c Release -o (Join-Path $root 'artifacts/legacy') --nologo -v:q
dotnet publish (Join-Path $root 'src/RuntimeAsync/RuntimeAsyncMicrobenchmark.csproj') `
  -c Release -o (Join-Path $root 'artifacts/runtime-async') --nologo -v:q

dotnet run (Join-Path $root '../runtime-async-benchmark/scripts/InspectMetadata.cs') -- `
  (Join-Path $root 'artifacts/legacy/LegacyMicrobenchmark.dll') `
  (Join-Path $root 'artifacts/runtime-async/RuntimeAsyncMicrobenchmark.dll') |
  Set-Content (Join-Path $results 'metadata-check.txt') -Encoding utf8

Get-CimInstance Win32_Processor |
  Select-Object Name, NumberOfCores, NumberOfLogicalProcessors |
  ConvertTo-Json | Set-Content (Join-Path $results 'cpu.json') -Encoding utf8
Get-CimInstance Win32_ComputerSystem |
  Select-Object Manufacturer, Model, TotalPhysicalMemory |
  ConvertTo-Json | Set-Content (Join-Path $results 'memory.json') -Encoding utf8

$orders = @(
  @('legacy', 'runtime-async')
)
if ($Passes -eq 'two') {
  $orders += ,@('runtime-async', 'legacy')
}

$runNumber = 0
$totalRuns = if ($Passes -eq 'two') { 4 } else { 2 }
foreach ($order in $orders) {
  foreach ($mode in $order) {
    $runNumber++
    $dllName = if ($mode -eq 'legacy') {
      'LegacyMicrobenchmark.dll'
    } else {
      'RuntimeAsyncMicrobenchmark.dll'
    }
    $dllPath = Join-Path $root "artifacts/$mode/$dllName"
    $modeValue = if ($mode -eq 'legacy') { 'legacy' } else { 'runtime-async' }
    $env:BENCHMARK_MODE = $modeValue
    Write-Host "Running $mode pass $runNumber/$totalRuns..."
    dotnet $dllPath | Set-Content (Join-Path $results "$mode-pass-$runNumber.txt") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "$mode microbenchmark failed" }
  }
}
Remove-Item Env:BENCHMARK_MODE -ErrorAction SilentlyContinue

python (Join-Path $PSScriptRoot 'summarize.py') $results
if ($LASTEXITCODE -ne 0) { throw 'summarize.py failed' }
Write-Host "Microbenchmark completed. Results: $results"

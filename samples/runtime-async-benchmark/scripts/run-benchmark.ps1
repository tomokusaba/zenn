[CmdletBinding()]
param(
  [int]$Threads = 20,
  [int]$RampSeconds = 3,
  [int]$DurationSeconds = 15,
  [int]$WarmupSeconds = 5,
  [int]$Repetitions = 3
)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$srcDir = Join-Path $root 'src'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = Join-Path $root "results/$stamp"
New-Item -ItemType Directory -Path $results -Force | Out-Null
Copy-Item (Join-Path $root 'jmeter/benchmark.jmx') $results

$networkName = 'ra-bench-net'
$pgContainer = 'ra-bench-pg'
$offContainer = 'ra-bench-off'
$onContainer = 'ra-bench-on'
$jmeterImage = 'docker.io/alpine/jmeter@sha256:e1ce583df9db0758e3d9fded8ef8f8e74b0b324d0f45947fc39ebec0fb945686'

Get-CimInstance Win32_Processor | Select-Object Name, NumberOfCores, NumberOfLogicalProcessors |
  ConvertTo-Json | Set-Content (Join-Path $results 'cpu.json') -Encoding utf8
Get-CimInstance Win32_ComputerSystem | Select-Object Manufacturer, Model, TotalPhysicalMemory |
  ConvertTo-Json | Set-Content (Join-Path $results 'memory.json') -Encoding utf8
@{
  startedUtc = (Get-Date).ToUniversalTime().ToString('o')
  threads = $Threads
  rampSeconds = $RampSeconds
  durationSeconds = $DurationSeconds
  warmupSeconds = $WarmupSeconds
  repetitions = $Repetitions
  jmeterImage = $jmeterImage
} | ConvertTo-Json | Set-Content (Join-Path $results 'parameters.json') -Encoding utf8

Write-Host "Ensuring Podman network $networkName..."
$existingNet = podman network ls --format '{{.Name}}' | Where-Object { $_ -eq $networkName }
if (-not $existingNet) {
  podman network create $networkName | Out-Null
}

Write-Host "Starting PostgreSQL 19 container..."
podman rm -f $pgContainer 2>$null | Out-Null
podman run -d --name $pgContainer --network $networkName `
  -e POSTGRES_USER=postgres -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=benchmarkdb `
  docker.io/library/postgres:19.0-bookworm | Out-Null

for ($i = 0; $i -lt 30; $i++) {
  podman exec $pgContainer pg_isready -U postgres -d benchmarkdb 2>$null | Out-Null
  if ($LASTEXITCODE -eq 0) { break }
  Start-Sleep -Seconds 1
}
if ($LASTEXITCODE -ne 0) { throw "PostgreSQL did not become ready." }

Write-Host "Building Runtime Async OFF and ON images..."
podman build --build-arg RUNTIME_ASYNC=off -t localhost/ra-bench-off:latest $srcDir
if ($LASTEXITCODE -ne 0) { throw "Failed to build OFF image" }
podman build --build-arg RUNTIME_ASYNC=on -t localhost/ra-bench-on:latest $srcDir
if ($LASTEXITCODE -ne 0) { throw "Failed to build ON image" }

Write-Host "Inspecting Runtime Async metadata in API, workload library, and Npgsql assemblies..."
$metadataDir = Join-Path $results 'metadata'
New-Item -ItemType Directory -Path $metadataDir -Force | Out-Null
foreach ($mode in @('off', 'on')) {
  $inspectContainer = "ra-inspect-$mode"
  podman rm -f $inspectContainer 2>$null | Out-Null
  podman create --name $inspectContainer "localhost/ra-bench-${mode}:latest" | Out-Null
  $modeDir = Join-Path $metadataDir $mode
  New-Item -ItemType Directory -Path $modeDir -Force | Out-Null
  podman cp "${inspectContainer}:/app/BenchmarkApi.dll" (Join-Path $modeDir 'BenchmarkApi.dll')
  podman cp "${inspectContainer}:/app/BenchmarkWorkloads.dll" (Join-Path $modeDir 'BenchmarkWorkloads.dll')
  podman cp "${inspectContainer}:/app/Npgsql.dll" (Join-Path $modeDir 'Npgsql.dll')
  podman rm -f $inspectContainer 2>$null | Out-Null
}

$metadataOutput = Join-Path $results 'metadata-check.txt'
dotnet run (Join-Path $PSScriptRoot 'InspectMetadata.cs') -- `
  (Join-Path $metadataDir 'off/BenchmarkApi.dll') `
  (Join-Path $metadataDir 'off/BenchmarkWorkloads.dll') `
  (Join-Path $metadataDir 'off/Npgsql.dll') `
  (Join-Path $metadataDir 'on/BenchmarkApi.dll') `
  (Join-Path $metadataDir 'on/BenchmarkWorkloads.dll') `
  (Join-Path $metadataDir 'on/Npgsql.dll') |
  Set-Content $metadataOutput -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw "Metadata inspection failed" }
Write-Host "Metadata evidence: $metadataOutput"

$connStr = "Host=$pgContainer;Port=5432;Database=benchmarkdb;Username=postgres;Password=postgres"

Write-Host "Starting API containers..."
podman rm -f $offContainer $onContainer 2>$null | Out-Null
podman run -d --name $offContainer --network $networkName -p 5201:8080 `
  -e "ConnectionStrings__benchmarkdb=$connStr" localhost/ra-bench-off:latest | Out-Null
podman run -d --name $onContainer --network $networkName -p 5202:8080 `
  -e "ConnectionStrings__benchmarkdb=$connStr" localhost/ra-bench-on:latest | Out-Null

$routes = @(
  @{ path = '/'; slug = 'root' },
  @{ path = '/file-read'; slug = 'file-read' },
  @{ path = '/async-fastpath'; slug = 'async-fastpath' },
  @{ path = '/async-suspend'; slug = 'async-suspend' },
  @{ path = '/db-read'; slug = 'db-read' },
  @{ path = '/db-multi'; slug = 'db-multi' }
)

Write-Host "Waiting for health and verifying all endpoints..."
foreach ($port in @(5201, 5202)) {
  $ok = $false
  for ($i = 0; $i -lt 20; $i++) {
    try {
      $res = Invoke-WebRequest -Uri "http://127.0.0.1:$port/health" -UseBasicParsing -TimeoutSec 2
      if ($res.StatusCode -eq 200) { $ok = $true; break }
    } catch {}
    Start-Sleep -Seconds 1
  }
  if (-not $ok) { throw "Service on port $port did not become healthy" }
  foreach ($r in $routes) {
    $resp = Invoke-WebRequest -Uri "http://127.0.0.1:$port$($r.path)" -UseBasicParsing -TimeoutSec 5
    if ($resp.Content -ne 'Hello World!') {
      throw "Unexpected response on port $port$($r.path): '$($resp.Content)'"
    }
  }
}
Write-Host "Smoke checks passed for all 6 routes on both OFF and ON."

$targets = @(
  @{ name = 'runtime-async-off'; container = $offContainer },
  @{ name = 'runtime-async-on'; container = $onContainer }
)

function Invoke-JMeter {
  param(
    [string]$TargetName,
    [string]$ContainerName,
    [string]$RoutePath,
    [string]$RunName,
    [int]$Seconds
  )
  $mount = "$($results -replace '\\','/'):/results:Z"
  podman run --rm --network "container:$ContainerName" --memory 1536m `
    --entrypoint /opt/apache-jmeter-5.6.3/bin/jmeter -v $mount `
    -e JVM_ARGS="-Xms256m -Xmx768m" `
    $jmeterImage `
    -n -t /results/benchmark.jmx -l "/results/$RunName.jtl" `
    "-Jhost=127.0.0.1" "-Jport=8080" "-Jtarget=$TargetName" "-Jpath=$RoutePath" `
    "-Jthreads=$Threads" "-Jramp=$RampSeconds" "-Jduration=$Seconds" | Out-Null
  if ($LASTEXITCODE -ne 0) { throw "JMeter failed for $RunName" }
}

try {
  foreach ($r in $routes) {
    Write-Host "=== Warming up $($r.path) ==="
    foreach ($t in $targets) {
      Invoke-JMeter -TargetName $t.name -ContainerName $t.container -RoutePath $r.path `
        -RunName "$($t.name)-$($r.slug)-warmup-1" -Seconds $WarmupSeconds
    }
    for ($rep = 1; $rep -le $Repetitions; $rep++) {
      $order = if ($rep % 2 -eq 1) { @($targets[0], $targets[1]) } else { @($targets[1], $targets[0]) }
      foreach ($t in $order) {
        Write-Host "Measuring $($t.name) $($r.path) (rep $rep/$Repetitions)..."
        Invoke-JMeter -TargetName $t.name -ContainerName $t.container -RoutePath $r.path `
          -RunName "$($t.name)-$($r.slug)-measured-$rep" -Seconds $DurationSeconds
      }
    }
  }
  python (Join-Path $PSScriptRoot 'summarize.py') $results
  if ($LASTEXITCODE -ne 0) { throw "summarize.py failed" }
  Write-Host "Benchmark completed. Results: $results"
}
finally {
  Write-Host "Cleaning up containers and network..."
  podman rm -f $offContainer $onContainer $pgContainer 2>$null | Out-Null
  podman network rm $networkName 2>$null | Out-Null
}

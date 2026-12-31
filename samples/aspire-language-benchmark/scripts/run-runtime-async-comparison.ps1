[CmdletBinding()]
param(
  [int]$Threads = 20,
  [int]$RampSeconds = 5,
  [int]$DurationSeconds = 30,
  [int]$WarmupSeconds = 10,
  [int]$Repetitions = 3
)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = Join-Path $root "results/runtime-async-comparison-$stamp"
New-Item -ItemType Directory -Path $results -Force | Out-Null
Copy-Item (Join-Path $root 'jmeter/benchmark.jmx') $results

$jmeterImage = 'docker.io/alpine/jmeter@sha256:e1ce583df9db0758e3d9fded8ef8f8e74b0b324d0f45947fc39ebec0fb945686'
$jitOriginal = podman ps --format '{{.Names}}' | Where-Object {
  $_ -like 'csharp-*' -and $_ -notlike 'csharp-aot-*'
} | Select-Object -First 1
$aotOriginal = podman ps --format '{{.Names}}' | Where-Object {
  $_ -like 'csharp-aot-*'
} | Select-Object -First 1
if (-not $jitOriginal -or -not $aotOriginal) {
  throw 'The Aspire C# JIT and C# Native AOT containers must be running.'
}

$networkName = (podman inspect $jitOriginal |
  ConvertFrom-Json).NetworkSettings.Networks.PSObject.Properties.Name
if (-not $networkName) { throw 'Could not determine the Aspire network.' }

$jitEnvFile = Join-Path $env:TEMP "ra-aspire-jit-$PID.env"
$aotEnvFile = Join-Path $env:TEMP "ra-aspire-aot-$PID.env"
podman inspect $jitOriginal --format '{{range .Config.Env}}{{println .}}{{end}}' |
  Set-Content $jitEnvFile -Encoding utf8
podman inspect $aotOriginal --format '{{range .Config.Env}}{{println .}}{{end}}' |
  Set-Content $aotEnvFile -Encoding utf8

Get-CimInstance Win32_Processor |
  Select-Object Name, NumberOfCores, NumberOfLogicalProcessors |
  ConvertTo-Json | Set-Content (Join-Path $results 'cpu.json') -Encoding utf8
Get-CimInstance Win32_ComputerSystem |
  Select-Object Manufacturer, Model, TotalPhysicalMemory |
  ConvertTo-Json | Set-Content (Join-Path $results 'memory.json') -Encoding utf8
@{
  startedUtc = (Get-Date).ToUniversalTime().ToString('o')
  host = '127.0.0.1'
  threads = $Threads
  rampSeconds = $RampSeconds
  durationSeconds = $DurationSeconds
  warmupSeconds = $WarmupSeconds
  repetitions = $Repetitions
  languages = @('csharp-off', 'csharp-on', 'csharp-aot-off', 'csharp-aot-on')
  network = $networkName
  jmeterImage = $jmeterImage
  jmeterEntryPoint = '/opt/apache-jmeter-5.6.3/bin/jmeter'
  note = 'All four modes use the same fixed JMeter entry point and JVM limit.'
} | ConvertTo-Json | Set-Content (Join-Path $results 'parameters.json') -Encoding utf8

Write-Host 'Building four independent Runtime Async endpoints...'
podman build -f (Join-Path $root 'comparison/csharp-off.Dockerfile') `
  -t localhost/aspire-csharp-ra-off:latest `
  (Join-Path $root 'csharp')
podman build -f (Join-Path $root 'comparison/csharp-on.Dockerfile') `
  -t localhost/aspire-csharp-ra-on:latest `
  (Join-Path $root 'csharp')
podman build -f (Join-Path $root 'comparison/csharp-aot-off.Dockerfile') `
  -t localhost/aspire-csharp-aot-ra-off:latest `
  (Join-Path $root 'csharp-aot')
podman build -f (Join-Path $root 'comparison/csharp-aot-on.Dockerfile') `
  -t localhost/aspire-csharp-aot-ra-on:latest `
  (Join-Path $root 'csharp-aot')

$metadataDir = Join-Path $results 'metadata'
New-Item -ItemType Directory -Path $metadataDir -Force | Out-Null
foreach ($mode in @('off', 'on')) {
  $inspectContainer = "ra-aspire-meta-$mode"
  podman rm -f $inspectContainer 2>$null | Out-Null
  podman create --name $inspectContainer "localhost/aspire-csharp-ra-${mode}:latest" |
    Out-Null
  podman cp "${inspectContainer}:/app/BenchmarkApi.dll" `
    (Join-Path $metadataDir "BenchmarkApi-$mode.dll")
  podman rm -f $inspectContainer | Out-Null
}
dotnet run (Join-Path $root '../runtime-async-benchmark/scripts/InspectMetadata.cs') -- `
  (Join-Path $metadataDir 'BenchmarkApi-off.dll') `
  (Join-Path $metadataDir 'BenchmarkApi-on.dll') |
  Set-Content (Join-Path $results 'metadata-check.txt') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw 'JIT metadata inspection failed' }

$targets = @(
  [pscustomobject]@{
    Name = 'csharp-off'
    Image = 'localhost/aspire-csharp-ra-off:latest'
    EnvFile = $jitEnvFile
    Original = $jitOriginal
  },
  [pscustomobject]@{
    Name = 'csharp-on'
    Image = 'localhost/aspire-csharp-ra-on:latest'
    EnvFile = $jitEnvFile
    Original = $jitOriginal
  },
  [pscustomobject]@{
    Name = 'csharp-aot-off'
    Image = 'localhost/aspire-csharp-aot-ra-off:latest'
    EnvFile = $aotEnvFile
    Original = $aotOriginal
  },
  [pscustomobject]@{
    Name = 'csharp-aot-on'
    Image = 'localhost/aspire-csharp-aot-ra-on:latest'
    EnvFile = $aotEnvFile
    Original = $aotOriginal
  }
)
$routes = @(
  [pscustomobject]@{ Path = '/'; Slug = 'root' },
  [pscustomobject]@{ Path = '/db-read'; Slug = 'db-read' }
)

function Invoke-JMeter {
  param(
    [string]$TargetName,
    [string]$ContainerName,
    [string]$Path,
    [string]$RunName,
    [int]$Seconds
  )
  $mount = "$($results -replace '\\','/'):/results:Z"
  podman run --rm --network "container:$ContainerName" --memory 3g `
    --entrypoint /opt/apache-jmeter-5.6.3/bin/jmeter `
    -v $mount -e JVM_ARGS='-Xms1024m -Xmx2048m' `
    $jmeterImage -n -t /results/benchmark.jmx -l "/results/$RunName.jtl" `
    "-Jhost=127.0.0.1" "-Jport=8080" "-Jlanguage=$TargetName" "-Jpath=$Path" `
    "-Jthreads=$Threads" "-Jramp=$RampSeconds" "-Jduration=$Seconds" |
    Out-Null
  if ($LASTEXITCODE -ne 0) { throw "JMeter failed for $RunName" }
}

try {
  podman stop $jitOriginal $aotOriginal | Out-Null
  foreach ($target in $targets) {
    $container = "ra-aspire-$($target.Name)"
    podman rm -f $container 2>$null | Out-Null
    podman run -d --name $container --network $networkName `
      --env-file $target.EnvFile $target.Image | Out-Null
  }

  foreach ($target in $targets) {
    $container = "ra-aspire-$($target.Name)"
    $ready = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
      Start-Sleep -Seconds 1
      $logs = podman logs --tail 50 $container 2>&1
      if ($LASTEXITCODE -eq 0 -and ($logs -match 'Application started')) {
        $ready = $true
        break
      }
    }
    if (-not $ready) { throw "$($target.Name) did not start." }
  }
  Write-Host 'All four OFF / ON endpoints are running on the Aspire network.'

  foreach ($target in $targets) {
    $container = "ra-aspire-$($target.Name)"
    foreach ($route in $routes) {
      Invoke-JMeter -TargetName $target.Name -ContainerName $container `
        -Path $route.Path -RunName "$($target.Name)-$($route.Slug)-warmup-1" `
        -Seconds $WarmupSeconds
      for ($run = 1; $run -le $Repetitions; $run++) {
        Write-Host "Measuring $($target.Name) $($route.Path) (rep $run/$Repetitions)..."
        Invoke-JMeter -TargetName $target.Name -ContainerName $container `
          -Path $route.Path -RunName "$($target.Name)-$($route.Slug)-measured-$run" `
          -Seconds $DurationSeconds
      }
    }
  }

  python (Join-Path $PSScriptRoot 'summarize.py') $results
  if ($LASTEXITCODE -ne 0) { throw 'summarize.py failed' }
  Write-Host "Benchmark completed. Results: $results"
}
finally {
  foreach ($name in @('ra-aspire-csharp-off', 'ra-aspire-csharp-on',
    'ra-aspire-csharp-aot-off', 'ra-aspire-csharp-aot-on')) {
    podman rm -f $name 2>$null | Out-Null
  }
  podman start $jitOriginal $aotOriginal 2>$null | Out-Null
  Remove-Item -Force $jitEnvFile, $aotEnvFile -ErrorAction SilentlyContinue
}

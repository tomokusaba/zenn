[CmdletBinding()]
param(
  [string]$HostName = '127.0.0.1',
  [int]$Threads = 20,
  [int]$RampSeconds = 5,
  [int]$DurationSeconds = 30,
  [int]$WarmupSeconds = 10,
  [int]$Repetitions = 3,
  [string[]]$Languages = @('csharp', 'csharp-aot', 'php', 'python', 'go', 'java')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = Join-Path $root "results/$stamp"
New-Item -ItemType Directory -Path $results -Force | Out-Null
Copy-Item (Join-Path $root 'jmeter/benchmark.jmx') $results
$ports = [ordered]@{
  csharp = 5101; 'csharp-aot' = 5106; php = 5102; python = 5103
  go = 5104; java = 5105
}
foreach ($language in $Languages) {
  if (-not $ports.Contains($language)) {
    throw "Unknown language '$language'. Valid values: $($ports.Keys -join ', ')"
  }
}
$selectedPorts = [ordered]@{}
foreach ($language in $Languages) { $selectedPorts[$language] = $ports[$language] }
$paths = @('/', '/db-read')
$jmeterImage = 'docker.io/alpine/jmeter@sha256:e1ce583df9db0758e3d9fded8ef8f8e74b0b324d0f45947fc39ebec0fb945686'

Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors |
  ConvertTo-Json | Set-Content (Join-Path $results 'cpu.json') -Encoding utf8
Get-CimInstance Win32_ComputerSystem | Select-Object Manufacturer,Model,TotalPhysicalMemory |
  ConvertTo-Json | Set-Content (Join-Path $results 'memory.json') -Encoding utf8
systeminfo | Select-String '^(OS Name|OS Version|Total Physical Memory)' |
  Set-Content (Join-Path $results 'environment.txt') -Encoding utf8
@{
  startedUtc = (Get-Date).ToUniversalTime().ToString('o')
  host = $HostName; threads = $Threads; rampSeconds = $RampSeconds
  durationSeconds = $DurationSeconds; warmupSeconds = $WarmupSeconds; repetitions = $Repetitions
  languages = $Languages
  jmeterImage = $jmeterImage
} | ConvertTo-Json | Set-Content (Join-Path $results 'parameters.json') -Encoding utf8
@'
dotnet: 11.0.1 runtime / 11.0.101 SDK
csharp-aot: .NET 11.0.101 Native AOT compiler / 11.0.1 runtime-deps
php: 8.6.1
python: 3.15.3
go: 1.27.5
java: Temurin 27.0.1.1+4
jmeter: 5.6.3 (third-party alpine/jmeter image)
aspire: 17.0.0
podman: 6.0.2
postgres: 19.0-bookworm
'@ | Set-Content (Join-Path $results 'versions.txt') -Encoding utf8
"Command: pwsh -File scripts/run-benchmark.ps1 -HostName '$HostName' -Threads $Threads -RampSeconds $RampSeconds -DurationSeconds $DurationSeconds -WarmupSeconds $WarmupSeconds -Repetitions $Repetitions -Languages $($Languages -join ',')" |
  Set-Content (Join-Path $results 'command.txt') -Encoding utf8
podman ps --format json | Set-Content (Join-Path $results 'containers.json') -Encoding utf8
$evidenceContainers = foreach ($language in $selectedPorts.Keys) {
  podman ps --format '{{.Names}}' | Where-Object {
    $_ -like "$language-*" -and ($language -ne 'csharp' -or $_ -notlike 'csharp-aot-*')
  } | Select-Object -First 1
}
$imageEvidence = foreach ($container in $evidenceContainers) {
  [pscustomobject]@{
    name = $container
    image = (podman inspect --format '{{.ImageName}}' $container).Trim()
    imageId = (podman inspect --format '{{.Image}}' $container).Trim()
    created = (podman inspect --format '{{.Created}}' $container).Trim()
  }
}
$imageEvidence | ConvertTo-Json | Set-Content (Join-Path $results 'images.json') -Encoding utf8

& (Join-Path $PSScriptRoot 'smoke.ps1') -HostName $HostName -Languages $Languages

foreach ($language in $selectedPorts.Keys) {
  foreach ($path in $paths) {
    $container = podman ps --format '{{.Names}}' | Where-Object {
      $_ -like "$language-*" -and ($language -ne 'csharp' -or $_ -notlike 'csharp-aot-*')
    } | Select-Object -First 1
    if (-not $container) { throw "No running container found for $language" }
    $route = if ($path -eq '/') { 'root' } else { 'db-read' }
    foreach ($phase in @('warmup', 'measured')) {
      $count = if ($phase -eq 'warmup') { 1 } else { $Repetitions }
      $seconds = if ($phase -eq 'warmup') { $WarmupSeconds } else { $DurationSeconds }
      for ($run = 1; $run -le $count; $run++) {
        $name = "$language-$route-$phase-$run"
        $jtl = Join-Path $results "$name.jtl"
        $report = Join-Path $results "$name-report"
        $mount = "$($results -replace '\\','/'):/results:Z"
        podman run --rm --network "container:$container" --memory 3g `
          -e JVM_XMN=256 -e JVM_XMS=1024 -e JVM_XMX=2048 -v $mount `
          $jmeterImage `
          -n -t /results/benchmark.jmx -l "/results/$name.jtl" -e -o "/results/$name-report" `
          "-Jhost=127.0.0.1" "-Jport=8080" "-Jlanguage=$language" "-Jpath=$path" `
          "-Jthreads=$Threads" "-Jramp=$RampSeconds" "-Jduration=$seconds"
        if ($LASTEXITCODE -ne 0) { throw "JMeter failed for $name" }
      }
    }
  }
}
& (Join-Path $PSScriptRoot 'summarize.ps1') -ResultsPath $results
Write-Host "Evidence: $results"

[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$required = @(
  'csharp/Program.cs','csharp/Dockerfile','csharp-aot/Program.cs',
  'csharp-aot/BenchmarkAotApi.csproj','csharp-aot/Dockerfile',
  'php/public/index.php','python/main.py','go/main.go',
  'java/src/main/java/benchmark/App.java','AppHost/Program.cs',
  'jmeter/benchmark.jmx','scripts/run-benchmark.ps1','README.md'
)
foreach ($path in $required) {
  if (-not (Test-Path (Join-Path $root $path))) { throw "Missing $path" }
}
$implementations = @(
  'csharp/Program.cs', 'csharp-aot/Program.cs', 'php/public/index.php',
  'python/main.py', 'go/main.go', 'java/src/main/java/benchmark/App.java'
)
foreach ($path in $implementations) {
  $source = Join-Path $root $path
  $text = Get-Content $source -Raw
  if ($text -notmatch 'Hello World!') { throw "$path lacks response contract" }
  if ($text -notmatch 'db-read') { throw "$path lacks /db-read" }
}
$aotProject = Get-Content (Join-Path $root 'csharp-aot/BenchmarkAotApi.csproj') -Raw
if ($aotProject -notmatch '<PublishAot>true</PublishAot>') {
  throw 'csharp-aot does not enable PublishAot'
}
$appHost = Get-Content (Join-Path $root 'AppHost/Program.cs') -Raw
if ($appHost -notmatch 'AddDockerfile\("csharp-aot", "\.\./csharp-aot"\)' -or
    $appHost -notmatch 'port: 5106') {
  throw 'AppHost does not expose csharp-aot on port 5106'
}
Write-Host 'Structure checks passed.'

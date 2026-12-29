[CmdletBinding()]
param(
  [string]$HostName = '127.0.0.1',
  [string[]]$Languages = @('csharp', 'csharp-aot', 'php', 'python', 'go', 'java')
)
$ErrorActionPreference = 'Stop'
$ports = @{
  csharp = 5101; 'csharp-aot' = 5106; php = 5102; python = 5103
  go = 5104; java = 5105
}
foreach ($entry in $ports.GetEnumerator()) {
  if ($Languages -notcontains $entry.Key) { continue }
  foreach ($path in @('/', '/db-read')) {
    $actual = (Invoke-WebRequest "http://$HostName`:$($entry.Value)$path" -UseBasicParsing).Content
    if ($actual -cne 'Hello World!') { throw "$($entry.Key)$path returned '$actual'" }
  }
}
Write-Host 'All endpoint contracts passed.'

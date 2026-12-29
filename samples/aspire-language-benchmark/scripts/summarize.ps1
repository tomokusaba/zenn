[CmdletBinding()]
param([Parameter(Mandatory)] [string]$ResultsPath)
$ErrorActionPreference = 'Stop'
python (Join-Path $PSScriptRoot 'summarize.py') $ResultsPath
if ($LASTEXITCODE -ne 0) { throw 'Failed to summarize JMeter evidence.' }

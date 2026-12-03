$ErrorActionPreference = "Stop"

$secretDirectory = Join-Path $PSScriptRoot "secrets"
New-Item -ItemType Directory -Path $secretDirectory -Force | Out-Null

foreach ($name in @("postgres_password.txt", "redis_password.txt")) {
    $path = Join-Path $secretDirectory $name
    if (-not (Test-Path $path)) {
        $bytes = [byte[]]::new(24)
        [System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
        [IO.File]::WriteAllText($path, [Convert]::ToHexString($bytes).ToLowerInvariant())
    }
}

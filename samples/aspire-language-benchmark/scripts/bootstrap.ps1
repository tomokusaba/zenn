[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$image = 'docker.io/alpine/jmeter@sha256:e1ce583df9db0758e3d9fded8ef8f8e74b0b324d0f45947fc39ebec0fb945686'
podman pull $image
podman image inspect $image | Out-Null
Write-Host "JMeter container image $image is ready."

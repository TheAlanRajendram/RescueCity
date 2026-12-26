<#
.SYNOPSIS
  Produces a clean, distributable offline Windows folder at unity/RescueCity/Builds/RescueCity-Windows-Offline.
#>
param(
    [switch]$SkipBuild,
    [string]$Project = (Join-Path $PSScriptRoot "..\unity\RescueCity")
)
$ErrorActionPreference = "Stop"
$Project = (Resolve-Path $Project).Path
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot "build.ps1") -Project $Project
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$src = Join-Path $Project "Builds\Windows"
$dst = Join-Path $Project "Builds\RescueCity-Windows-Offline"
if (Test-Path $dst) { Remove-Item -Recurse -Force $dst }
New-Item -ItemType Directory -Force $dst | Out-Null

# Copy everything except Unity's internal IL2CPP debug backup folder.
Get-ChildItem $src | Where-Object { $_.Name -notlike "*_BackUpThisFolder_*" } | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $dst -Recurse -Force
}
Copy-Item (Join-Path $repoRoot "unity\PLAY_OFFLINE.txt") -Destination (Join-Path $dst "PLAY_OFFLINE.txt") -Force
Copy-Item (Join-Path $repoRoot "unity\THIRD_PARTY.md") -Destination (Join-Path $dst "THIRD_PARTY.md") -Force

$mb = [math]::Round(((Get-ChildItem $dst -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "Packaged offline build: $dst ($mb MB)" -ForegroundColor Green

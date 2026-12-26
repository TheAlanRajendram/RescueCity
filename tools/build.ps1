<#
.SYNOPSIS
  Builds the Windows (IL2CPP x64) game into unity/RescueCity/Builds/Windows.
  Uses the live Editor if it has the project open, otherwise batch mode.
.EXAMPLE
  ./tools/build.ps1
  ./tools/build.ps1 -Development
#>
param(
    [switch]$Development,
    [string]$Project = (Join-Path $PSScriptRoot "..\unity\RescueCity")
)
$ErrorActionPreference = "Stop"
$Project = (Resolve-Path $Project).Path
$unity = Join-Path $env:LOCALAPPDATA "Unity\bin\unity.exe"
if (-not (Test-Path $unity)) { $unity = "unity" }
$env:UNITY_NO_BANNER = "1"
$output = Join-Path $Project "Builds\Windows\RescueCity.exe"
$dev = if ($Development) { "true" } else { "false" }

$live = (& $unity status --project-path $Project --format json 2>$null | Out-String) -match '"state":\s*"ready"'
if ($live) {
    Write-Host "Building via live Editor..." -ForegroundColor Cyan
    $code = "var r = RescueCity.EditorTools.BuildScript.Build(@`"$output`", $dev); return r.summary.result.ToString() + `" `" + (r.summary.totalSize / 1048576) + `" MB`";"
    & $unity command script eval $code --project-path $Project --timeout 3600
}
else {
    Write-Host "Building in batch mode..." -ForegroundColor Cyan
    $extra = @("-executeMethod", "RescueCity.EditorTools.BuildScript.BuildWindows", "-buildOutput", $output)
    if ($Development) { $extra += "-development" }
    & $unity run $Project -- @extra
    if ($LASTEXITCODE -ne 0) { Write-Host "BUILD FAILED (exit $LASTEXITCODE)" -ForegroundColor Red; exit $LASTEXITCODE }
}
if (-not (Test-Path $output)) { Write-Host "BUILD FAILED (no exe)" -ForegroundColor Red; exit 1 }
Write-Host "Built: $output" -ForegroundColor Green

<#
.SYNOPSIS
  Runs Rescue City tests. Uses the live Editor if it has this project open, otherwise batch mode.
.EXAMPLE
  ./tools/test.ps1                 # EditMode + PlayMode
  ./tools/test.ps1 -Mode EditMode -Filter CityTests
#>
param(
    [ValidateSet("All", "EditMode", "PlayMode")] [string]$Mode = "All",
    [string]$Filter = "",
    [string]$Project = (Join-Path $PSScriptRoot "..\unity\RescueCity")
)
$ErrorActionPreference = "Stop"
$Project = (Resolve-Path $Project).Path
$unity = Join-Path $env:LOCALAPPDATA "Unity\bin\unity.exe"
if (-not (Test-Path $unity)) { $unity = "unity" }
$env:UNITY_NO_BANNER = "1"

$live = (& $unity status --project-path $Project --format json 2>$null | Out-String) -match '"state":\s*"ready"'
$modes = if ($Mode -eq "All") { @("EditMode", "PlayMode") } else { @($Mode) }
$failed = $false

foreach ($m in $modes) {
    Write-Host "== $m tests ($(if ($live) { 'live Editor' } else { 'batch mode' })) ==" -ForegroundColor Cyan
    if ($live) {
        $cliMode = if ($m -eq "EditMode") { "editor" } else { "playmode" }
        $cmd = @("command", "test", "run", "--project-path", $Project, "--mode", $cliMode, "--async-tests", "--format", "json")
        if ($Filter) { $cmd += @("--filter", $Filter) }
        $start = & $unity @cmd 2>&1 | Out-String
        if ($start -notmatch '"id":\s*"([0-9a-f]+)"') { Write-Host $start; $failed = $true; continue }
        $id = $Matches[1]
        do {
            Start-Sleep 3
            $s = & $unity command test status --project-path $Project --id $id --format json 2>$null | Out-String
        } while ($s -notmatch '"status":\s*"(completed|failed|cancelled)"')
        if ($s -match '"summary":\s*(\{[^}]*\})') { Write-Host $Matches[1] }
        if ($s -match '"failed":\s*[1-9]' -or $s -match '"status":\s*"(failed|cancelled)"') {
            $failed = $true
            & $unity command test status --project-path $Project --id $id --detail failures 2>&1 | Write-Host
        }
    }
    else {
        $out = Join-Path $Project "Logs\test-results-$m.xml"
        $cmd = @("test", $Project, "--mode", $m, "-o", $out)
        if ($Filter) { $cmd += @("--filter", $Filter) }
        & $unity @cmd
        if ($LASTEXITCODE -ne 0) { $failed = $true }
    }
}
if ($failed) { Write-Host "TESTS FAILED" -ForegroundColor Red; exit 1 }
Write-Host "ALL TESTS PASSED" -ForegroundColor Green

#Requires -RunAsAdministrator
<#
Removes the PCDiagnostics fleet-monitoring agent's scheduled task and local config from this machine.
#>
param(
    [string]$TaskName = "FullstackITSolutions PCDiagnostics Agent"
)

$ErrorActionPreference = "Stop"

Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
Write-Host "Unregistered scheduled task '$TaskName' (if it existed)."

$configDir = Join-Path $env:ProgramData "FullstackITSolutions\PCDiagnostics"
if (Test-Path $configDir) {
    Remove-Item -Recurse -Force $configDir
    Write-Host "Removed $configDir"
}

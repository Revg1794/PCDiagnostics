#Requires -RunAsAdministrator
<#
Installs the PCDiagnostics fleet-monitoring agent on this machine:
  1. Writes the agent's local config (API key + collector URL) to %ProgramData%.
  2. Registers a daily Scheduled Task, running elevated, that runs the agent exe.

Usage:
  .\install-agent.ps1 -ApiKey "<key from the dashboard's Add Machine page>" -CollectorUrl "http://fullstack-server.<tailnet>.ts.net" -AgentExePath "C:\path\to\PCDiagnostics.Agent.exe"
#>
param(
    [Parameter(Mandatory = $true)][string]$ApiKey,
    [Parameter(Mandatory = $true)][string]$CollectorUrl,
    [Parameter(Mandatory = $true)][string]$AgentExePath,
    [string]$MachineLabel = $env:COMPUTERNAME,
    [string]$TaskName = "FullstackITSolutions PCDiagnostics Agent",
    [string]$DailyTime = "09:00"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $AgentExePath)) {
    throw "Agent exe not found at '$AgentExePath'."
}

# Resolve to an absolute path — Scheduled Tasks run with a different working directory than this
# script, so a relative path here would fail silently at run time (the task just never launches).
$AgentExePath = (Resolve-Path $AgentExePath).Path

$configDir = Join-Path $env:ProgramData "FullstackITSolutions\PCDiagnostics"
New-Item -ItemType Directory -Force -Path $configDir | Out-Null

$config = [ordered]@{
    MachineLabel  = $MachineLabel
    ApiKey        = $ApiKey
    CollectorUrl  = $CollectorUrl
}
$configPath = Join-Path $configDir "agent-config.json"
$config | ConvertTo-Json | Set-Content -Path $configPath -Encoding utf8

Write-Host "Wrote agent config to $configPath"

$action = New-ScheduledTaskAction -Execute $AgentExePath -WorkingDirectory (Split-Path $AgentExePath -Parent)
$trigger = New-ScheduledTaskTrigger -Daily -At $DailyTime
$principal = New-ScheduledTaskPrincipal -UserId "SYSTEM" -LogonType ServiceAccount -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -DontStopOnIdleEnd -ExecutionTimeLimit (New-TimeSpan -Minutes 30)

Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue

Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings `
    -Description "Runs the Fullstack IT Solutions PC health scan and reports it to the fleet dashboard." | Out-Null

Write-Host "Registered scheduled task '$TaskName' to run daily at $DailyTime as SYSTEM."
Write-Host "Run it once now to verify with: Start-ScheduledTask -TaskName '$TaskName'"

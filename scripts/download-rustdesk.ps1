<#
Downloads the pinned RustDesk releases this project bundles for remote control (Phase C), and stages
them where the Server/Agent projects expect to find them at publish time.

These are large third-party binaries and are deliberately NOT committed to this repo (see
.gitignore) — run this once before publishing a build that includes remote control. Building from
source without running this first still works for everything else; only the RustDesk pieces will be
missing from the output.

Versions are pinned deliberately, not "latest" — the exact install/config sequence in
RustDeskInstaller.cs and RustDeskServiceRegistration.cs was verified by hand against these specific
releases. Bumping the version requires re-verifying that sequence, not just changing a number here.
#>

$ErrorActionPreference = "Stop"

$ServerVersion = "1.1.16"
$ClientVersion = "1.4.9"
$NssmVersion = "2.24"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$ServerDestDir = Join-Path $RepoRoot "src\PCDiagnostics.Server\RustDesk"
$AgentDestDir = Join-Path $RepoRoot "src\PCDiagnostics.Agent\RustDesk"

function Get-FileIfMissing($Url, $OutFile) {
    if (Test-Path $OutFile) {
        Write-Host "Already present: $OutFile"
        return
    }
    Write-Host "Downloading $Url ..."
    Invoke-WebRequest -Uri $Url -OutFile $OutFile
}

# --- Server: hbbs.exe / hbbr.exe ---
New-Item -ItemType Directory -Force -Path $ServerDestDir | Out-Null
if (-not (Test-Path (Join-Path $ServerDestDir "hbbs.exe"))) {
    $serverZip = Join-Path $ServerDestDir "rustdesk-server.zip"
    Get-FileIfMissing `
        "https://github.com/rustdesk/rustdesk-server/releases/download/$ServerVersion/rustdesk-server-windows-x86_64-unsigned.zip" `
        $serverZip
    Write-Host "Extracting hbbs.exe / hbbr.exe ..."
    $extractDir = Join-Path $ServerDestDir "_extract"
    Expand-Archive -Path $serverZip -DestinationPath $extractDir -Force
    Copy-Item (Join-Path $extractDir "x86_64\hbbs.exe") $ServerDestDir -Force
    Copy-Item (Join-Path $extractDir "x86_64\hbbr.exe") $ServerDestDir -Force
    Remove-Item $extractDir -Recurse -Force
    Remove-Item $serverZip -Force -ErrorAction SilentlyContinue
}

# --- NSSM: wraps hbbs/hbbr as real Windows Services (they don't implement the Service Control
# Manager protocol themselves — confirmed by testing, not an assumption). Public domain. ---
if (-not (Test-Path (Join-Path $ServerDestDir "nssm.exe"))) {
    $nssmZip = Join-Path $ServerDestDir "nssm.zip"
    Get-FileIfMissing "https://nssm.cc/release/nssm-$NssmVersion.zip" $nssmZip
    Write-Host "Extracting nssm.exe ..."
    $extractDir = Join-Path $ServerDestDir "_nssm_extract"
    Expand-Archive -Path $nssmZip -DestinationPath $extractDir -Force
    Copy-Item (Join-Path $extractDir "nssm-$NssmVersion\win64\nssm.exe") $ServerDestDir -Force
    Remove-Item $extractDir -Recurse -Force
    Remove-Item $nssmZip -Force -ErrorAction SilentlyContinue
}

# --- Agent: RustDesk client installer ---
New-Item -ItemType Directory -Force -Path $AgentDestDir | Out-Null
Get-FileIfMissing `
    "https://github.com/rustdesk/rustdesk/releases/download/$ClientVersion/rustdesk-$ClientVersion-x86_64.exe" `
    (Join-Path $AgentDestDir "rustdesk-client.exe")

Write-Host ""
Write-Host "Done. Server binaries: $ServerDestDir"
Write-Host "      Client installer: $AgentDestDir"

# Copyright (C) 2026 rughinnit
# SPDX-License-Identifier: GPL-2.0-or-later

param(
    [string]$DriverDir = (Join-Path $PSScriptRoot "..\driver\canon-x64-build")
)

$ErrorActionPreference = "Stop"
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Run this script from an elevated PowerShell window."
}

$DriverDir = (Resolve-Path $DriverDir).Path
$prepare = Join-Path $PSScriptRoot "prepare-driver-package.ps1"
if (Test-Path -LiteralPath $prepare) {
    Write-Output "=== Preparing signed driver package with embedded proxy ==="
    & powershell -NoProfile -ExecutionPolicy Bypass -File $prepare -DriverDir $DriverDir
    if ($LASTEXITCODE -ne 0) { throw "Driver package preparation failed with exit code $LASTEXITCODE" }
}
$inf = Join-Path $DriverDir "CNQ3200.INF"
$cer = Join-Path $DriverDir "CNQ3200_x64_LocalTest.cer"
if (-not (Test-Path -LiteralPath $inf)) { throw "Missing INF: $inf" }
if (-not (Test-Path -LiteralPath $cer)) { throw "Missing signing certificate: $cer" }

Write-Output "=== Importing local test signing certificate ==="
$cert = Get-PfxCertificate -FilePath $cer
Write-Output ("Subject: {0}" -f $cert.Subject)
Write-Output ("Thumbprint: {0}" -f $cert.Thumbprint)
foreach ($store in "Root", "TrustedPublisher") {
    Import-Certificate -FilePath $cer -CertStoreLocation ("Cert:\LocalMachine\" + $store) | Out-Null
    Write-Output ("Trusted in LocalMachine\{0}" -f $store)
}

Write-Output "=== Removing old CNQ3200 driver packages ==="
$d = (pnputil /enum-drivers 2>&1) -join "`n"
$blocks = $d -split "`r?`n(?=Published Name:)"
foreach ($b in $blocks) {
    if ($b -match "Original Name:\s+cnq3200\.inf") {
        $pub = if ($b -match "Published Name:\s+(\S+)") { $Matches[1] } else { $null }
        if ($pub) {
            & pnputil.exe /delete-driver $pub /uninstall /force | Out-Null
        }
    }
}

Write-Output "=== Adding and installing CNQ3200 x64 package ==="
& pnputil.exe /add-driver $inf /install
if ($LASTEXITCODE -ne 0) { throw "pnputil /add-driver failed with exit code $LASTEXITCODE" }
& pnputil.exe /scan-devices | Out-Null
Start-Sleep -Seconds 2

Write-Output "=== Adding Canon TWAIN folder to machine PATH ==="
$canonDir = "C:\Windows\twain_32\CNQ3200"
$machinePath = [Environment]::GetEnvironmentVariable("Path", "Machine")
$parts = @($machinePath -split ";" | Where-Object { $_ -ne "" })
if ($parts -notcontains $canonDir) {
    [Environment]::SetEnvironmentVariable("Path", (($parts + $canonDir) -join ";"), "Machine")
    Write-Output "Added $canonDir"
} else {
    Write-Output "Already present: $canonDir"
}

Write-Output "=== Verifying ==="
$devs = @(Get-PnpDevice -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -match "VID_04A9&PID_2216" })
Write-Output ("CanoScan device count: {0}" -f $devs.Count)
foreach ($dv in $devs) {
    Write-Output ("  Name={0} Status={1} Present={2} Class={3} Problem={4}" -f $dv.FriendlyName, $dv.Status, $dv.Present, $dv.Class, $dv.Problem)
}
Write-Output ("TWAIN folder exists: {0}" -f (Test-Path "C:\Windows\twain_32\CNQ3200\cisds.ds"))
Write-Output ("Canon ScanGear registry exists: {0}" -f (Test-Path "HKLM:\SOFTWARE\WOW6432Node\Canon\ScanGear\8.5\Devices\CNQ3200"))
Write-Output "=== Installing patched ScanGear TWAIN data source ==="
$twainDir = "C:\Windows\twain_32\CNQ3200"
$proxy = Join-Path $PSScriptRoot "..\native\cisds_proxy.ds"
if (-not (Test-Path -LiteralPath $proxy)) { throw "Missing patched proxy: $proxy" }
$cisds = Join-Path $twainDir "cisds.ds"
$backup = Join-Path $twainDir "cisds_original.ds"
$originalBackup = Join-Path (Split-Path $DriverDir -Parent) "cisds_original.ds"
if (-not (Test-Path -LiteralPath $cisds)) { throw "Canon TWAIN files were not copied to $twainDir. Connect the scanner and rerun." }
if (-not (Test-Path -LiteralPath $backup)) {
    if (-not (Test-Path -LiteralPath $originalBackup)) { throw "Missing original Canon CISDS.DS backup at $originalBackup" }
    Copy-Item -LiteralPath $originalBackup -Destination $backup -Force
    Write-Output "Backed up original cisds.ds to $backup"
}
Copy-Item -LiteralPath $proxy -Destination $cisds -Force
Write-Output "Installed patched cisds.ds"
Write-Output "Done. Open a new PowerShell window or sign out/in before relying on the updated machine PATH."

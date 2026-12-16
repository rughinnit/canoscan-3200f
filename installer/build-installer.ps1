# Copyright (C) 2026 rughinnit
# SPDX-License-Identifier: GPL-2.0-or-later

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$stage = Join-Path $PSScriptRoot "stage"
$zip = Join-Path $PSScriptRoot "payload.zip"
$setupSource = Join-Path $PSScriptRoot "CanoScan3200FSetup.cs"
$manifest = Join-Path $PSScriptRoot "installer.manifest"
$setupOut = Join-Path $root "CanoScan3200F-Setup.exe"

# Proprietary Canon inputs are local build inputs and are not tracked in git.
if (-not (Test-Path (Join-Path $root "driver\canon-x64-build\CNQ3200.INF"))) {
    throw "Missing local Canon driver package at driver\canon-x64-build\CNQ3200.INF. Prepare it from a legally obtained Canon ScanGear 8.5.1.1 package; it is not redistributed in this repository."
}
if (-not (Test-Path (Join-Path $root "firmware-0054.bin"))) {
    throw "Missing local firmware-0054.bin. Extract it from a legally obtained Canon CNQL1210.DLL; it is not redistributed in this repository."
}

# Build the native TWAIN proxy if needed.
$proxy = Join-Path $root "native\cisds_proxy.ds"
if (-not (Test-Path $proxy)) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "native\build-native.ps1")
    if ($LASTEXITCODE -ne 0) { throw "Native TWAIN proxy build failed." }
}

# Embed the patched proxy in the driver package and re-sign the catalog so
# Windows driver reinstalls do not restore the original Canon cisds.ds.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "setup\prepare-driver-package.ps1")
if ($LASTEXITCODE -ne 0) { throw "Driver package preparation failed." }
$originalBackup = Join-Path $root "driver\cisds_original.ds"
if (-not (Test-Path $originalBackup)) { throw "Missing original Canon CISDS.DS backup at driver\cisds_original.ds." }

# Build the control panel.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1")
if ($LASTEXITCODE -ne 0) { throw "Control panel build failed." }
# Build the 32-bit ScanGear launcher.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build-scangear.ps1")
if ($LASTEXITCODE -ne 0) { throw "ScanGear launcher build failed." }

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Path (Join-Path $stage "panel"), (Join-Path $stage "driver"), (Join-Path $stage "native"), (Join-Path $stage "original") -Force | Out-Null

# Panel payload
$panelFiles = @(
    "CanoScanControlPanel.exe", "ScanGearLauncher.exe", "firmware-0054.bin", "bottom-limit.txt",
    "README.md", "SETUP.md", "DISCLAIMER.md", "LICENSE", "THIRD_PARTY_NOTICES.md"
)
foreach ($f in $panelFiles) {
    $src = Join-Path $root $f
    if (-not (Test-Path $src)) { throw "Missing panel file: $f" }
    Copy-Item -LiteralPath $src -Destination (Join-Path $stage "panel\$f") -Force
}

# Driver package payload (contains the embedded patched CISDS.DS).
Copy-Item -Path (Join-Path $root "driver\canon-x64-build\*") -Destination (Join-Path $stage "driver") -Recurse -Force

# Original Canon CISDS.DS backup for fresh installs (kept outside the driver package).
Copy-Item -LiteralPath $originalBackup -Destination (Join-Path $stage "original\cisds_original.ds") -Force

# Native patched TWAIN data source
Copy-Item -LiteralPath $proxy -Destination (Join-Path $stage "native\cisds_proxy.ds") -Force

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$args = @(
    "/nologo", "/platform:x64", "/optimize+", "/target:winexe",
    "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll",
    "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll",
    "/r:System.Core.dll", "/r:System.dll",
    "/win32manifest:$manifest",
    "/resource:$zip,payload.zip",
    "/resource:$(Join-Path $root 'LICENSE'),LICENSE",
    "/resource:$(Join-Path $root 'THIRD_PARTY_NOTICES.md'),THIRD_PARTY_NOTICES.md",
    "/out:$setupOut",
    $setupSource
)
& $csc @args
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed with exit code $LASTEXITCODE" }
Write-Output ("Built " + $setupOut + " (" + [math]::Round((Get-Item $setupOut).Length / 1MB, 2) + " MB)")

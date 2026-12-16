# Copyright (C) 2026 rughinnit
# SPDX-License-Identifier: GPL-2.0-or-later

param(
    [Parameter(Mandatory = $true)]
    [string]$SetupExe,
    [string]$RepoRoot = (Join-Path $PSScriptRoot ".."),
    [switch]$Force
)

$ErrorActionPreference = "Stop"

$SetupExe = (Resolve-Path -LiteralPath $SetupExe).Path
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path

if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot "installer\build-installer.ps1"))) {
    throw "RepoRoot does not look like the canoscan-3200f repository: $RepoRoot"
}

$sevenZip = $null
$cmd = Get-Command "7z.exe" -ErrorAction SilentlyContinue
if ($cmd) {
    $sevenZip = $cmd.Source
} elseif (Test-Path -LiteralPath "C:\Program Files\7-Zip\7z.exe") {
    $sevenZip = "C:\Program Files\7-Zip\7z.exe"
} elseif (Test-Path -LiteralPath "C:\Program Files (x86)\7-Zip\7z.exe") {
    $sevenZip = "C:\Program Files (x86)\7-Zip\7z.exe"
}
if (-not $sevenZip) {
    throw "7-Zip (7z.exe) is required to extract the original Canon SetupSG.exe package."
}

$driverRoot = Join-Path $RepoRoot "driver"
$driverBuild = Join-Path $driverRoot "canon-x64-build"
$firmwarePath = Join-Path $RepoRoot "firmware-0054.bin"

if (Test-Path -LiteralPath $driverBuild) {
    $existing = Get-ChildItem -LiteralPath $driverBuild -Force -ErrorAction SilentlyContinue
    if ($existing -and -not $Force) {
        throw "Destination $driverBuild already exists. Rerun with -Force to replace it."
    }
    Remove-Item -LiteralPath $driverBuild -Recurse -Force
}
New-Item -ItemType Directory -Path $driverRoot -Force | Out-Null

$extractDir = Join-Path ([IO.Path]::GetTempPath()) ("canoscan3200-canon-" + [Guid]::NewGuid().ToString("N"))
try {
    New-Item -ItemType Directory -Path $extractDir -Force | Out-Null
    Write-Output "Extracting $SetupExe"
    & $sevenZip x -y ("-o" + $extractDir) $SetupExe | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "7-Zip failed to extract $SetupExe (exit code $LASTEXITCODE)"
    }

    $sourceRoot = $null
    foreach ($inf in (Get-ChildItem -LiteralPath $extractDir -Filter "CNQ3200.INF" -Recurse -File)) {
        $candidate = $inf.Directory.FullName
        if ((Test-Path -LiteralPath (Join-Path $candidate "CNQ3200")) -and
            (Test-Path -LiteralPath (Join-Path $candidate "CNQSG85"))) {
            $sourceRoot = $candidate
            break
        }
    }
    if (-not $sourceRoot) {
        throw "Could not find the Canon CNQ3200 driver layout (CNQ3200.INF, CNQ3200, CNQSG85) inside $SetupExe"
    }
    Write-Output "Found original Canon driver files in $sourceRoot"

    $infOriginalPath = Join-Path $sourceRoot "CNQ3200.INF"
    $orig = Get-Content -LiteralPath $infOriginalPath -Raw
    if ($orig -match 'CatalogFile\.NTamd64' -or $orig -match '\[CNQ3200Install\.NTamd64\]') {
        throw "The supplied CNQ3200.INF is already modified for x64. Provide the original Canon SetupSG.exe package."
    }

    New-Item -ItemType Directory -Path $driverBuild -Force | Out-Null
    Copy-Item -Path (Join-Path $sourceRoot "*") -Destination $driverBuild -Recurse -Force
    $infPath = Join-Path $driverBuild "CNQ3200.INF"
    Copy-Item -LiteralPath $infPath -Destination (Join-Path $driverBuild "CNQ3200.INF.orig") -Force

    # Convert the original 32-bit Canon INF into a signed x64/Windows 11 compatible package.
    $t = $orig
    $t = $t -replace 'Signature="\$CHICAGO\$"', 'Signature="$Windows NT$"'
    $t = $t -replace 'CatalogFile\.NTx86=CNQ3200\.CAT', 'CatalogFile.NTamd64=CNQ3200_x64.cat'
    $t = $t -replace '(?m)^DefaultDestDir=11\s*$', "DefaultDestDir=11`r`nStiFiles=10,SysWOW64`r`nSysFiles.NT=10,SysWOW64"
    $t = $t -replace '(?m)^\[Manufacturer\]\r?\n%Mfg%=Models\s*$', "[Manufacturer]`r`n%Mfg%=Models,NTamd64`r`n`r`n[Models.NTamd64]`r`n%LPTENUM\CNQ3200.DeviceDesc%=CNQ3200Install,USB\VID_04A9&PID_2216"
    $t = $t -replace '(?m)^(HKLM,"%SGDKEY%","[^"]+",),"', '${1}0x00004000,"'
    $t = $t -replace '(?m)^(HKLM,"%SGDKEY%","[^"]+",)0x00010001,', '${1}0x00014001,'
    $t = $t -replace '(?m)^(HKLM,"%STIKEY%","[^"]+",)0x00010001,', '${1}0x00014001,'
    $t = $t -replace '(?m)^HKCR,CLSID\\\{C48C14E0-2D4F-11d7-A24D-00105A5E4E0E\},,,"Canon USD"', 'HKCR,CLSID\{C48C14E0-2D4F-11d7-A24D-00105A5E4E0E},,0x00004000,"Canon USD"'
    $t = $t -replace '(?m)^HKCR,CLSID\\\{C48C14E0-2D4F-11d7-A24D-00105A5E4E0E\}\\InProcServer32,,,.*$', 'HKCR,CLSID\{C48C14E0-2D4F-11d7-A24D-00105A5E4E0E}\InProcServer32,,0x00004000,%10%\SysWOW64\CNQU85.DLL'
    $t = $t -replace '(?m)^HKCR,CLSID\\\{C48C14E0-2D4F-11d7-A24D-00105A5E4E0E\}\\InProcServer32,ThreadingModel,,.*$', 'HKCR,CLSID\{C48C14E0-2D4F-11d7-A24D-00105A5E4E0E}\InProcServer32,ThreadingModel,0x00004000,"Both"'
    $append = @"

[CNQ3200Install.NTamd64]
Include=sti.inf
Needs=STI.USBSection
SubClass=StillImage
DeviceType=1
DeviceSubType=0x1
DeviceData=CNQ3200DeviceData
AddReg=CNQ3200Addreg
CopyFiles=StiFiles,SysFiles.NT,CNQ3200DsFiles,ColorFiles.NT,CNQ200MediaFiles
UninstallSection=Uninstall.NT
ICMProfiles="sRGB Color Space Profile.icm"
Capabilities=1
Events=PushButton.Events
DriverVer=09/08/2003, 8.5.1.1

[CNQ3200Install.NTamd64.Services]
Include=sti.inf
Needs=STI.USBSection.Services
"@
    $append = $append -replace 'CNQ200MediaFiles', 'CNQMediaFiles'
    $t = $t.TrimEnd() + "`r`n" + $append + "`r`n"
    [IO.File]::WriteAllText($infPath, ($t -replace "`r?`n", "`r`n"), [Text.Encoding]::ASCII)
    Write-Output "Prepared x64 driver INF at $infPath"

    $dllPath = Join-Path $driverBuild "CNQ3200\CNQL1210.DLL"
    if (-not (Test-Path -LiteralPath $dllPath)) {
        throw "Missing Canon CNQL1210.DLL at $dllPath"
    }
    $dll = [IO.File]::ReadAllBytes($dllPath)
    $offset = 0x3A8C0
    $length = 0x9A44
    if ($dll.Length -lt ($offset + $length)) {
        throw "CNQL1210.DLL is too small to contain firmware 0054."
    }
    $fw = New-Object byte[] $length
    [Array]::Copy($dll, $offset, $fw, 0, $length)
    [IO.File]::WriteAllBytes($firmwarePath, $fw)
    $fwHash = (Get-FileHash -LiteralPath $firmwarePath -Algorithm MD5).Hash.ToLowerInvariant()
    if ($fwHash -ne "ff0cae403c646b9ae089dc2670379d64") {
        throw "Extracted firmware MD5 mismatch: $fwHash"
    }
    Write-Output "Extracted firmware 0054 to $firmwarePath (39,492 bytes, MD5 $fwHash)"
    Write-Output "Next: powershell -ExecutionPolicy Bypass -File .\installer\build-installer.ps1"
} finally {
    if (Test-Path -LiteralPath $extractDir) {
        Remove-Item -LiteralPath $extractDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

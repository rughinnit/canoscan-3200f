# Copyright (C) 2026 rughinnit
# SPDX-License-Identifier: GPL-2.0-or-later

$ErrorActionPreference = "Stop"

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vsPath = $null
if (Test-Path $vswhere) {
    $vsPath = & $vswhere -latest -products * -property installationPath 2>$null | Select-Object -First 1
}
if (-not $vsPath) { $vsPath = "E:\SDKs\Microsoft Visual Studio\2022\BuildTools" }
$vcvars = Join-Path $vsPath "VC\Auxiliary\Build\vcvars32.bat"
if (-not (Test-Path $vcvars)) {
    throw "Visual Studio Build Tools vcvars32.bat not found under $vsPath"
}

Push-Location $PSScriptRoot
try {
    $cmd = "call `"$vcvars`" >nul && cl /nologo /LD /TC /O2 /MT /W3 /D_CRT_SECURE_NO_WARNINGS twain_proxy.c /link /DEF:twain_proxy.def /OUT:cisds_proxy.ds user32.lib gdi32.lib advapi32.lib"
    cmd /c $cmd
    if ($LASTEXITCODE -ne 0) { throw "Native proxy build failed with exit code $LASTEXITCODE" }
    Write-Output ("Built " + (Join-Path $PSScriptRoot "cisds_proxy.ds"))
} finally {
    Pop-Location
}

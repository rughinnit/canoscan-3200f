# Copyright (C) 2026 rughinnit
# SPDX-License-Identifier: GPL-2.0-or-later

param(
    [string]$OutDir = $PSScriptRoot
)

$ErrorActionPreference = "Stop"
$csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "32-bit .NET Framework csc.exe not found at $csc"
}
$source = Join-Path $PSScriptRoot "ScanGearLauncher.cs"
$out = Join-Path $OutDir "ScanGearLauncher.exe"
& $csc /nologo /platform:x86 /optimize+ /unsafe /target:winexe /r:System.Windows.Forms.dll /out:"$out" "$source"
if ($LASTEXITCODE -ne 0) {
    throw "ScanGear launcher compilation failed with exit code $LASTEXITCODE"
}
Write-Output "Built $out"

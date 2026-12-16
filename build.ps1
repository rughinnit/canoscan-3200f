# Copyright (C) 2026 rughinnit
# SPDX-License-Identifier: GPL-2.0-or-later

param(
    [string]$OutDir = $PSScriptRoot
)

$ErrorActionPreference = "Stop"
$cscCandidates = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw "C# compiler csc.exe from .NET Framework 4.x was not found."
}
$source = Join-Path $PSScriptRoot "CanoScanControlPanel.cs"
$pipelineSource = Join-Path $PSScriptRoot "ScanPipeline.cs"
$settingsSource = Join-Path $PSScriptRoot "AdvancedSettingsPanel.cs"
$out = Join-Path $OutDir "CanoScanControlPanel.exe"
& $csc /nologo /platform:x64 /optimize+ /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"$out" "$source" "$pipelineSource" "$settingsSource"
if ($LASTEXITCODE -ne 0) {
    throw "Control panel compilation failed with exit code $LASTEXITCODE"
}
Write-Output "Built $out"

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
$out = Join-Path $OutDir "CanoScanControlPanel.exe"
& $csc /nologo /platform:x64 /optimize+ /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"$out" "$source"
if ($LASTEXITCODE -ne 0) {
    throw "Control panel compilation failed with exit code $LASTEXITCODE"
}
Write-Output "Built $out"

$launcherSource = Join-Path $PSScriptRoot "FoxitNativeLauncher.cs"
$launcherOut = Join-Path $OutDir "FoxitNativeLauncher.exe"
& $csc /nologo /platform:x86 /optimize+ /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"$launcherOut" "$launcherSource"
if ($LASTEXITCODE -ne 0) {
    throw "Foxit launcher compilation failed with exit code $LASTEXITCODE"
}
Write-Output "Built $launcherOut"

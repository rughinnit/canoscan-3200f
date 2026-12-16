# Copyright (C) 2026 rughinnit
# SPDX-License-Identifier: GPL-2.0-or-later

param(
    [string]$DriverDir = (Join-Path $PSScriptRoot "..\driver\canon-x64-build"),
    [string]$ProxyPath = (Join-Path $PSScriptRoot "..\native\cisds_proxy.ds")
)

$ErrorActionPreference = "Stop"

$DriverDir = (Resolve-Path -LiteralPath $DriverDir).Path
$ProxyPath = (Resolve-Path -LiteralPath $ProxyPath).Path
$inf = Join-Path $DriverDir "CNQ3200.INF"
$canonDir = Join-Path $DriverDir "CNQSG85"
$cisds = Join-Path $canonDir "CISDS.DS"
$cdf = Join-Path $DriverDir "CNQ3200_x64.cdf"
$cat = Join-Path $DriverDir "CNQ3200_x64.cat"
$cer = Join-Path $DriverDir "CNQ3200_x64_LocalTest.cer"
$driverRoot = Split-Path -Parent $DriverDir
$original = Join-Path $driverRoot "cisds_original.ds"
$pfx = Join-Path $driverRoot "CNQ3200_x64_LocalTest.pfx"
$pfxPassword = "CanoScan3200F-local-test"
$subject = "CN=CanoScan 3200F x64 Local Test"

if (-not (Test-Path -LiteralPath $inf)) {
    throw "Missing driver INF: $inf. Prepare the Canon CNQ3200 x64 package under driver\canon-x64-build first."
}
if (-not (Test-Path -LiteralPath $ProxyPath)) {
    throw "Missing patched TWAIN proxy: $ProxyPath. Run native\build-native.ps1 first."
}
if (-not (Test-Path -LiteralPath $canonDir)) {
    throw "Missing Canon ScanGear directory: $canonDir"
}

$proxyHash = (Get-FileHash -LiteralPath $ProxyPath -Algorithm SHA256).Hash
$currentHash = if (Test-Path -LiteralPath $cisds) { (Get-FileHash -LiteralPath $cisds -Algorithm SHA256).Hash } else { "" }

if ($currentHash -ne $proxyHash -and -not (Test-Path -LiteralPath $original)) {
    if (-not (Test-Path -LiteralPath $cisds)) {
        throw "Missing Canon CISDS.DS in package and no original backup exists."
    }
    Copy-Item -LiteralPath $cisds -Destination $original -Force
    Write-Output "Saved original Canon CISDS.DS to $original"
}
if (-not (Test-Path -LiteralPath $original)) {
    throw "Missing original Canon CISDS.DS backup at $original. Restore the original Canon driver files and rerun."
}
if ((Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash -eq $proxyHash) {
    throw "Original Canon CISDS.DS backup is identical to the proxy; restore the real Canon CISDS.DS."
}

Copy-Item -LiteralPath $ProxyPath -Destination $cisds -Force
Write-Output "Embedded patched proxy as CNQSG85\CISDS.DS"

# Generate the catalog input listing every file in the driver package.
$files = New-Object System.Collections.Generic.List[string]
$files.Add($inf)
foreach ($name in @("DELSG.EXE", "SETUPSG.EXE")) {
    $p = Join-Path $DriverDir $name
    if (Test-Path -LiteralPath $p) { $files.Add($p) }
}
foreach ($sub in @("CNQ3200", "CNQSG85")) {
    $subDir = Join-Path $DriverDir $sub
    if (Test-Path -LiteralPath $subDir) {
        Get-ChildItem -LiteralPath $subDir -File -Recurse | Sort-Object FullName | ForEach-Object {
            $files.Add($_.FullName)
        }
    }
}

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("[CatalogHeader]")
$lines.Add("Name=CNQ3200_x64.cat")
$lines.Add("ResultDir=$DriverDir")
$lines.Add("CatalogVersion=2")
$lines.Add("HashAlgorithms=SHA256")
$lines.Add("PageHashes=false")
$lines.Add("Encoding=UTF8")
$lines.Add("")
$lines.Add("[CatalogFiles]")
$index = 1
foreach ($file in $files) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Missing catalog input file: $file" }
    $lines.Add(("<HASH>f{0:D4}={1}" -f $index, $file))
    $index++
}
Set-Content -LiteralPath $cdf -Value $lines -Encoding ASCII
Write-Output "Updated catalog definition $cdf ($($files.Count) files)"

$kitBin = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
function Find-KitTool([string]$name) {
    $found = Get-ChildItem -LiteralPath $kitBin -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName ("x64\" + $name) } |
        Where-Object { Test-Path -LiteralPath $_ } |
        Select-Object -First 1
    if (-not $found) { throw "Windows SDK tool not found: $name under $kitBin" }
    return $found
}
$makecat = Find-KitTool "makecat.exe"
$signtool = Find-KitTool "signtool.exe"
Write-Output "Using $makecat"
Write-Output "Using $signtool"

if (-not (Test-Path -LiteralPath $pfx)) {
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $subject -CertStoreLocation "Cert:\CurrentUser\My" -KeyExportPolicy Exportable -FriendlyName "CanoScan 3200F x64 Local Test" -NotAfter (Get-Date).AddYears(5) -ErrorAction Stop
    $secure = ConvertTo-SecureString -String $pfxPassword -AsPlainText -Force
    Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $secure -Force | Out-Null
    Remove-Item -LiteralPath $cert.PSPath -Force
    Write-Output "Created local test signing key $pfx"
}

$secure = ConvertTo-SecureString -String $pfxPassword -AsPlainText -Force
$imported = Import-PfxCertificate -FilePath $pfx -Password $secure -CertStoreLocation "Cert:\CurrentUser\My" -ErrorAction Stop
try {
    Export-Certificate -Cert $imported -FilePath $cer -Force | Out-Null
    Write-Output ("Signing certificate: {0} ({1})" -f $imported.Subject, $imported.Thumbprint)

    $out = & $makecat -v $cdf 2>&1
    $makecatExit = $LASTEXITCODE
    if ($out) { $out | ForEach-Object { Write-Output ("  " + $_.ToString().Trim()) } }
    if ($makecatExit -ne 0) { throw "makecat failed with exit code $makecatExit" }

    $out = & $signtool sign /f $pfx /p $pfxPassword /fd SHA256 $cat 2>&1
    $signExit = $LASTEXITCODE
    if ($out) { $out | ForEach-Object { Write-Output ("  " + $_.ToString().Trim()) } }
    if ($signExit -ne 0) { throw "signtool sign failed with exit code $signExit" }

    $sig = Get-AuthenticodeSignature -LiteralPath $cat
    if ($sig.SignerCertificate -eq $null) { throw "Catalog signature was not written." }
    Write-Output ("Signed catalog {0} with {1}" -f $cat, $sig.SignerCertificate.Subject)
    Write-Output "Prepared signed driver package with embedded patched CISDS.DS"
} finally {
    Remove-Item -LiteralPath $imported.PSPath -Force -ErrorAction SilentlyContinue
}

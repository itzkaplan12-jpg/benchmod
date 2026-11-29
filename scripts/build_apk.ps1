<#
  build_apk.ps1
  Patches a Gorilla Tag APK with BenchMod and re-signs it.

  Usage:
    .\scripts\build_apk.ps1 -Apk "C:\gt\GorillaTag.apk" -ModDll ".\BenchMod\bin\Release\BenchMod.dll"

  Requires: apktool, zipalign, apksigner, keytool (Android SDK build-tools on PATH),
            and a LemonLoader-patched APK as -Apk.

  Notes:
    - The input APK must already have the MelonLoader runtime inside it.
      LemonLoader's on-device patcher produces that file; this script only adds the mod.
    - A fresh debug keystore is generated on first run at keystore\bench.jks.
      Android will refuse to install over an existing install with a different key.
#>
param(
    [Parameter(Mandatory = $true)][string]$Apk,
    [Parameter(Mandatory = $true)][string]$ModDll,
    [string]$OutApk,
    [string]$ModsRelPath = 'assets\Mods'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not (Test-Path $Apk))    { throw "APK not found: $Apk" }
if (-not (Test-Path $ModDll)) { throw "ModDll not found: $ModDll" }

foreach ($tool in 'apktool', 'zipalign', 'apksigner') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) {
        throw "$tool not on PATH. Install Android build-tools and add them."
    }
}

$work    = Join-Path ([System.IO.Path]::GetTempPath()) ("bench_apk_" + [guid]::NewGuid().ToString('N'))
$decoded = Join-Path $work 'decoded'
$unsigned = Join-Path $work 'unsigned.apk'
$aligned  = Join-Path $work 'aligned.apk'

if (-not $OutApk) {
    $base   = [System.IO.Path]::GetFileNameWithoutExtension($Apk)
    $OutApk = Join-Path $root ("dist\" + $base + "-bench.apk")
}
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $OutApk) | Out-Null

Write-Host "decoding $Apk"
apktool d -f -q $Apk -o $decoded | Out-Null

$modsDir = Join-Path $decoded $ModsRelPath
New-Item -ItemType Directory -Force -Path $modsDir | Out-Null
Copy-Item $ModDll (Join-Path $modsDir ([System.IO.Path]::GetFileName($ModDll))) -Force
Write-Host "injected mod -> $ModsRelPath"

Write-Host 'rebuilding'
apktool b -q $decoded -o $unsigned | Out-Null
if (-not (Test-Path $unsigned)) { throw 'apktool rebuild produced no APK' }

Write-Host 'aligning'
zipalign -f -p 4 $unsigned $aligned | Out-Null

# keystore
$ksDir = Join-Path $root 'keystore'
$ks    = Join-Path $ksDir 'bench.jks'
$alias = 'bench'
$pass  = 'benchmod'
if (-not (Test-Path $ks)) {
    New-Item -ItemType Directory -Force -Path $ksDir | Out-Null
    Write-Host 'generating debug keystore'
    keytool -genkeypair -v -keystore $ks -alias $alias `
        -keyalg RSA -keysize 2048 -validity 10000 `
        -storepass $pass -keypass $pass `
        -dname "CN=BenchMod, OU=Bench, O=Bench, L=NA, S=NA, C=NA" | Out-Null
}

Write-Host 'signing'
apksigner sign --ks $ks --ks-key-alias $alias `
    --ks-pass "pass:$pass" --key-pass "pass:$pass" `
    --out $OutApk $aligned | Out-Null

if (-not (Test-Path $OutApk)) { throw 'signing produced no APK' }
apksigner verify $OutApk

Remove-Item -Recurse -Force $work
Write-Host ("done -> " + $OutApk) -ForegroundColor Green

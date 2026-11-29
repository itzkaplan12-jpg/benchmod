<#
  dump_il2cpp.ps1
  Pulls a Quest game's IL2CPP metadata and produces the class/field list
  BenchMod needs to bind against.

  Usage:
    .\scripts\dump_il2cpp.ps1 -Package com.something.gilla

  Requires: adb on PATH, Il2CppDumper.exe (download from its GitHub releases,
  point -Dumper at it, or drop it in tools\Il2CppDumper\).

  Output:
    dump\classes.txt      every type name, sorted
    dump\fields.txt       type -> field list
    dump\dump.cs          full generated C# stubs (if Il2CppDumper emitted them)
#>
param(
    [Parameter(Mandatory = $true)][string]$Package,
    [string]$Dumper,
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $OutDir) { $OutDir = Join-Path $root 'dump' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if (-not (Get-Command adb -ErrorAction SilentlyContinue)) { throw 'adb not on PATH.' }

$devices = (adb devices) -split "`n" | Where-Object { $_ -match "`tdevice$" }
if (-not $devices) { throw 'No Quest detected. Plug in USB and accept the debugging prompt.' }

# --- locate the APK ---
Write-Host "locating $Package"
$apkPath = (adb shell "pm path $Package") -replace '^package:', '' -replace "`r", ''
$apkPath = $apkPath | Select-Object -First 1
if (-not $apkPath) { throw "$Package is not installed on the headset." }
Write-Host "  $apkPath"

$work = Join-Path $OutDir 'apk'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$localApk = Join-Path $work 'base.apk'
adb pull $apkPath $localApk | Out-Null
if (-not (Test-Path $localApk)) { throw 'APK pull failed.' }

# --- extract il2cpp payload ---
Write-Host 'extracting il2cpp payload'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($localApk)

$soFile = $zip.Entries | Where-Object { $_.FullName -match 'lib/arm64-v8a/libil2cpp\.so$' } | Select-Object -First 1
if (-not $soFile) { $soFile = $zip.Entries | Where-Object { $_.FullName -match 'libil2cpp\.so$' } | Select-Object -First 1 }
$mdFile = $zip.Entries | Where-Object { $_.FullName -match 'global-metadata\.dat$' } | Select-Object -First 1

if (-not $soFile) { $zip.Dispose(); throw 'libil2cpp.so not found - this game is not IL2CPP. Tell the bench; Mono path is different.' }
if (-not $mdFile) { $zip.Dispose(); throw 'global-metadata.dat not found.' }

$soOut = Join-Path $work 'libil2cpp.so'
$mdOut = Join-Path $work 'global-metadata.dat'
[System.IO.Compression.ZipFileExtensions]::ExtractToFile($soFile, $soOut, $true)
[System.IO.Compression.ZipFileExtensions]::ExtractToFile($mdFile, $mdOut, $true)
$zip.Dispose()
Write-Host "  $(('{0:N1}' -f ((Get-Item $soOut).Length / 1MB))) MB libil2cpp.so"
Write-Host "  $(('{0:N1}' -f ((Get-Item $mdOut).Length / 1MB))) MB global-metadata.dat"

# --- locate Il2CppDumper ---
if (-not $Dumper) {
    $candidates = @(
        (Join-Path $root 'tools\Il2CppDumper\Il2CppDumper.exe'),
        (Join-Path $root 'tools\Il2CppDumper.exe')
    )
    $Dumper = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Dumper -or -not (Test-Path $Dumper)) {
    throw @'
Il2CppDumper.exe not found.

Download it: https://github.com/Perfare/Il2CppDumper/releases
Extract to tools\Il2CppDumper\ then rerun, or pass -Dumper "C:\path\Il2CppDumper.exe"
'@
}

# --- run dumper ---
$dumpOut = Join-Path $OutDir 'il2cpp'
New-Item -ItemType Directory -Force -Path $dumpOut | Out-Null
Write-Host 'running Il2CppDumper (this takes a minute)'
Push-Location $dumpOut
try {
    & $Dumper $soOut $mdOut | Out-Null
} finally {
    Pop-Location
}

# --- flatten into something greppable ---
$dumpCs = Get-ChildItem -Path $dumpOut -Filter 'dump.cs' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
if ($dumpCs) {
    Copy-Item $dumpCs.FullName (Join-Path $OutDir 'dump.cs') -Force

    $text  = Get-Content $dumpCs.FullName -Raw
    $types = [regex]::Matches($text, '(?m)^\s*(?:public|internal|private)?\s*(?:sealed\s+|abstract\s+|partial\s+)*class\s+([A-Za-z_][A-Za-z0-9_]*)') |
             ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    $types | Set-Content (Join-Path $OutDir 'classes.txt')

    $fieldLines = [regex]::Matches($text, '(?m)^\s*(?:public|internal|private|protected)[^\n;=]*?\s([A-Za-z_][A-Za-z0-9_]*)\s*;') |
                  ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    $fieldLines | Set-Content (Join-Path $OutDir 'fields.txt')

    Write-Host ("classes: " + $types.Count) -ForegroundColor Green
    Write-Host ("fields:  " + $fieldLines.Count) -ForegroundColor Green
} else {
    Write-Host 'dump.cs not produced - check the Il2CppDumper output above' -ForegroundColor DarkYellow
}

Write-Host ''
Write-Host 'next: find the player and monster classes'
Write-Host '  Select-String -Path .\dump\classes.txt -Pattern "Player|Monster|Enemy|Creature"'
Write-Host ''
Write-Host 'then open .\dump\dump.cs and read the fields on those classes.'
Write-Host "output: $OutDir"

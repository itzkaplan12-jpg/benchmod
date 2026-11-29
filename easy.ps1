<#
  easy.ps1 - one command does everything up to deployment.

  Usage:
    .\easy.ps1
    .\easy.ps1 -Package com.vendor.gilla
    .\easy.ps1 -Package com.vendor.gilla -SkipDump

  What it does:
    1. checks adb / dotnet / headset
    2. finds the game on the headset
    3. dumps its classes (skipped if dump already exists)
    4. prints the likely player and monster classes
    5. pulls reference assemblies
    6. builds BenchMod.dll
    7. pushes the DLL to /sdcard/Mods/
#>
param(
    [string]$Package,
    [switch]$SkipDump
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Step($n, $text) { Write-Host ""; Write-Host "[$n] $text" -ForegroundColor Cyan }
function Ok($text)        { Write-Host "    $text" -ForegroundColor Green }
function Warn($text)      { Write-Host "    $text" -ForegroundColor DarkYellow }
function Die($text)       { Write-Host ""; Write-Host "STOP: $text" -ForegroundColor Red; exit 1 }

# ---------- 1. tools ----------
Step 1 'checking tools'

if (-not (Get-Command adb -ErrorAction SilentlyContinue)) {
    Die 'adb missing. Run: winget install Google.PlatformTools   then reopen PowerShell.'
}
Ok ('adb ' + ((adb version) | Select-Object -First 1))

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Die 'dotnet missing. Run: winget install Microsoft.DotNet.SDK.8   then reopen PowerShell.'
}
Ok ('dotnet ' + (dotnet --version))

# ---------- 2. headset ----------
Step 2 'looking for the headset'

$devices = (adb devices) -split "`n" | Where-Object { $_ -match "`tdevice$" }
if (-not $devices) {
    Die 'No Quest found. Plug in USB, put the headset on, tap Allow on the debugging prompt.'
}
Ok 'headset connected'

# ---------- 3. find the game ----------
Step 3 'finding the game'

if (-not $Package) {
    Write-Host '    scanning installed packages for likely candidates...'
    $all = adb shell pm list packages | ForEach-Object { $_ -replace '^package:', '' -replace "`r", '' }
    $hits = $all | Where-Object { $_ -match 'gilla|gorilla|monster|vr' }

    if (-not $hits) {
        Write-Host ''
        Write-Host '    No obvious match. Here is every package on the headset:' -ForegroundColor DarkYellow
        $all | Where-Object { $_ -notmatch '^com\.(oculus|meta|android)' } | ForEach-Object { Write-Host "      $_" }
        $Package = Read-Host '    Paste the package name of the game'
    } elseif (@($hits).Count -eq 1) {
        $Package = @($hits)[0]
        Ok ("found " + $Package)
    } else {
        Write-Host '    several candidates:' -ForegroundColor DarkYellow
        @($hits) | ForEach-Object { Write-Host "      $_" }
        $Package = Read-Host '    Paste the one that is the game'
    }
}

if (-not $Package) { Die 'No package name given.' }
$installed = (adb shell pm path $Package) -replace '^package:', '' -replace "`r", ''
if (-not $installed) { Die "$Package is not installed on the headset. Install it from the store first." }
Ok ("installed: " + $Package)

# ---------- 4. dump ----------
Step 4 'reading the game classes'

$dumpFile = Join-Path $root 'dump\classes.txt'
if ($SkipDump -and (Test-Path $dumpFile)) {
    Warn 'skipped (dump already exists)'
} else {
    $dumper = Join-Path $root 'tools\Il2CppDumper\Il2CppDumper.exe'
    if (-not (Test-Path $dumper)) {
        Die @'
Il2CppDumper missing.

  Download: https://github.com/Perfare/Il2CppDumper/releases
  Extract so this file exists:  tools\Il2CppDumper\Il2CppDumper.exe
  Then run this script again.
'@
    }
    & (Join-Path $root 'scripts\dump_il2cpp.ps1') -Package $Package | Out-Host
    if (-not (Test-Path $dumpFile)) { Die 'Dump did not produce dump\classes.txt. Check the output above.' }
}

$classes = Get-Content $dumpFile
Ok ($classes.Count.ToString() + ' classes read')

# ---------- 5. suggest names ----------
Step 5 'likely names to bind'

$playerHits  = $classes | Where-Object { $_ -match 'Player|Avatar|Rig|Local|Controller' } | Select-Object -First 12
$monsterHits = $classes | Where-Object { $_ -match 'Monster|Enemy|Creature|Hostile|Entity|NPC' } | Select-Object -First 12

Write-Host ''
Write-Host '    PLAYER candidates:' -ForegroundColor Cyan
if ($playerHits) { $playerHits | ForEach-Object { Write-Host "      $_" } } else { Warn 'none matched - open dump\classes.txt yourself' }

Write-Host ''
Write-Host '    MONSTER candidates:' -ForegroundColor Cyan
if ($monsterHits) { $monsterHits | ForEach-Object { Write-Host "      $_" } } else { Warn 'none matched - open dump\classes.txt yourself' }

# ---------- 6. refs ----------
Step 6 'pulling reference assemblies'

& (Join-Path $root 'scripts\fetch_refs.ps1') -FromDevice -Package $Package | Out-Host
if (-not (Test-Path (Join-Path $root 'refs\Assembly-CSharp.dll'))) {
    Die @'
Assembly-CSharp.dll not generated.

  Launch the LemonLoader-patched game once, sit at the menu 30 seconds, close it,
  then run this script again.
'@
}
Ok 'refs ready'

# ---------- 7. build ----------
Step 7 'building BenchMod.dll'

$dll = Join-Path $root 'BenchMod\bin\Release\BenchMod.dll'
if (Test-Path $dll) { Remove-Item $dll -Force }

dotnet build (Join-Path $root 'BenchMod\BenchMod.csproj') -c Release --nologo -v q | Out-Host
if (-not (Test-Path $dll)) { Die 'Build failed. Read the errors above.' }
Ok ('built ' + $dll)

# ---------- 8. deploy ----------
Step 8 'pushing to the headset'

adb shell mkdir -p /sdcard/Mods | Out-Null
adb push $dll /sdcard/Mods/ | Out-Null
$check = adb shell "ls /sdcard/Mods/BenchMod.dll"
if ($check -notmatch 'BenchMod') { Die 'Push failed.' }
Ok 'BenchMod.dll on the headset'

# ---------- done ----------
Write-Host ''
Write-Host '======================================================' -ForegroundColor Green
Write-Host ' DONE. Launch the game.' -ForegroundColor Green
Write-Host '======================================================' -ForegroundColor Green
Write-Host ''
Write-Host ' The BENCH window appears top-left. B or Y toggles it.'
Write-Host ''
Write-Host ' The sliders do nothing until you fill the config.' -ForegroundColor DarkYellow
Write-Host ' Config path on the headset:'
Write-Host "   /sdcard/Android/data/$Package/files/MelonLoader/UserData/BenchMod/bench.json"
Write-Host ''
Write-Host ' Pull it after the first launch:'
Write-Host "   adb pull /sdcard/Android/data/$Package/files/MelonLoader/UserData/BenchMod/bench.json .\bench.json"
Write-Host ''
Write-Host ' Package name for reference:'
Write-Host "   $Package"
Write-Host ''

<#
  fetch_refs.ps1
  Copies the game + Unity assemblies a BenchMod build needs into refs/.

  Usage:
    .\scripts\fetch_refs.ps1 -ManagedDir "C:\gt\apktool\assets\bin\Data\Managed"
    .\scripts\fetch_refs.ps1 -Apk     "C:\gt\GorillaTag.apk"

  With -Apk the script decodes the APK with apktool into a temp folder first.
#>
param(
    [string]$ManagedDir,
    [string]$Apk
)

$ErrorActionPreference = 'Stop'
$root    = Split-Path -Parent $PSScriptRoot
$refsDir = Join-Path $root 'refs'

$wanted = @(
    'Assembly-CSharp.dll',
    'UnityEngine.dll',
    'UnityEngine.CoreModule.dll',
    'UnityEngine.IMGUIModule.dll',
    'UnityEngine.InputLegacyModule.dll',
    'UnityEngine.PhysicsModule.dll',
    'UnityEngine.XRModule.dll',
    'UnityEngine.AnimationModule.dll',
    'UnityEngine.AssetBundleModule.dll',
    'UnityEngine.AudioModule.dll',
    'UnityEngine.ImageConversionModule.dll',
    'UnityEngine.JSONSerializeModule.dll',
    'UnityEngine.ParticleSystemModule.dll',
    'UnityEngine.UI.dll',
    'UnityEngine.UIModule.dll',
    'Photon3Unity3D.dll',
    'Photon.Realtime.dll',
    'PhotonUnityNetworking.dll',
    'Il2CppInterop.Runtime.dll',
    'Il2Cppmscorlib.dll'
)

if ($Apk) {
    if (-not (Get-Command apktool -ErrorAction SilentlyContinue)) {
        throw 'apktool not on PATH. Install it or pass -ManagedDir instead.'
    }
    $work = Join-Path ([System.IO.Path]::GetTempPath()) ("gt_decode_" + [guid]::NewGuid().ToString('N'))
    Write-Host "decoding $Apk -> $work"
    apktool d -f -q $Apk -o $work | Out-Null
    $ManagedDir = Join-Path $work 'assets\bin\Data\Managed'
}

if (-not $ManagedDir -or -not (Test-Path $ManagedDir)) {
    throw "ManagedDir not found. Pass -ManagedDir or -Apk."
}

New-Item -ItemType Directory -Force -Path $refsDir | Out-Null

$found = 0
$missing = @()
foreach ($name in $wanted) {
    $src = Join-Path $ManagedDir $name
    if (Test-Path $src) {
        Copy-Item $src (Join-Path $refsDir $name) -Force
        $found++
    } else {
        $missing += $name
    }
}

Write-Host "copied $found assemblies into refs/"
if ($missing.Count) {
    Write-Host ("not present (fine if the game does not ship it): " + ($missing -join ', ')) -ForegroundColor DarkYellow
}

if (-not (Test-Path (Join-Path $refsDir 'Assembly-CSharp.dll'))) {
    throw 'Assembly-CSharp.dll is required and was not found. Wrong Managed folder?'
}
Write-Host 'refs ready' -ForegroundColor Green

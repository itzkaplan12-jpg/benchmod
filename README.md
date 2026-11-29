# BenchMod — Unity Quest game mod

Config-driven mod for any Unity **IL2CPP** game on Meta Quest. Speed, extended arm reach, entity ESP.
Binds to a game by name, not by hardcoded offsets — fill `config/bench.json` and it works.

Built for **LemonLoader** (MelonLoader on Android). Ships as a `.dll` plugin.

## Features

| Feature | Control | How it binds |
|---|---|---|
| Speed | slider 1.0x – 1.35x (safe) | overwrites float fields on the player class, eased over ~12 frames, originals restored on unload |
| Long arms | slider 1.0x – 2.2x | pushes hand transforms outward from the head each frame |
| Entity ESP | toggle | scans for the monster class, projects to screen with name + distance |
| Tagged-only filter | toggle | reads configured bool fields to highlight tagged entities |
| Menu | B / Y button | draggable IMGUI window, live config reload |

## How binding works

Nothing is hardcoded. `config/bench.json` names what to touch:

```json
{
  "playerClass": "PlayerController",
  "speedFields": ["maxSpeed", "velocityLimit"],
  "speedBase": 6.5,
  "leftHandTransforms": ["Hands/Left"],
  "rightHandTransforms": ["Hands/Right"],
  "monsterClass": "Monster",
  "monsterNameField": "displayName",
  "monsterTagFields": ["isHostile"]
}
```

`playerClass` and `monsterClass` are **type names**, not paths — the mod scans loaded assemblies
and matches on name. Transform paths are relative to the player or the camera; whichever resolves first wins.

`speedBase` is the game's natural speed. The slider multiplies it, so `x1.25` at `speedBase 6.5`
writes `8.1` into every field in `speedFields`.

**Safe speed is on by default.** The multiplier is capped at 1.35x and eased toward the target over
roughly 12 frames (`Mathf.Lerp` at 0.08), so a slider move never snaps the value in a single tick.
Turn `safe` off in the menu to unlock up to 3.0x — the raw value is written immediately and is far
more visible to server-side movement checks.

## Finding the names

```powershell
.\scripts\dump_il2cpp.ps1 -Package com.vendor.game
```

Pulls the APK, extracts `libil2cpp.so` + `global-metadata.dat`, runs Il2CppDumper, and writes:

```
dump/classes.txt   every type name
dump/fields.txt    every field name
dump/dump.cs       full generated C# stubs
```

Grep for candidates:

```powershell
Select-String -Path .\dump\classes.txt -Pattern "Player|Monster|Enemy|Creature|NPC"
```

Then open `dump/dump.cs` and read the fields on the class you found. That gives you
`speedFields`, `monsterNameField`, and `monsterTagFields`.

Needs `Il2CppDumper.exe` in `tools/Il2CppDumper/` — from
https://github.com/Perfare/Il2CppDumper/releases

## Build

```powershell
# 1. launch the LemonLoader-patched game once, sit at the menu ~30s, close it
# 2. pull the generated interop assemblies
.\scripts\fetch_refs.ps1 -FromDevice

# 3. build
dotnet build .\BenchMod\BenchMod.csproj -c Release
#    -> BenchMod\bin\Release\BenchMod.dll
```

`refs/` is gitignored. Game assemblies are not redistributed here.

## Install

```powershell
adb shell mkdir -p /sdcard/Mods
adb push .\BenchMod\bin\Release\BenchMod.dll /sdcard/Mods/
```

Config lives at `/sdcard/Android/data/<package>/files/MelonLoader/UserData/BenchMod/bench.json`.
A template is written on first launch — fill it, then hit **reload config** in the menu.

## Version drift

Every game-facing member is reflected and fails soft:

- Missing type → feature silently disables, `_status` in the menu says what is wrong
- Missing field → skipped, other fields still apply
- Original float values are captured before the first write and restored on unload

## Layout

```
BenchMod/BenchMod.cs       plugin source
BenchMod/BenchMod.csproj   build, references refs/
config/bench.json          example binding
scripts/dump_il2cpp.ps1    extract + dump game classes
scripts/fetch_refs.ps1     pull interop assemblies from headset
scripts/build_apk.ps1      inject + sign APK
.github/workflows/         CI
```

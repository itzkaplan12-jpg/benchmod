# BenchMod — Quest mod

Speed, long arms, wall bounce and entity ESP for a Unity IL2CPP game on Meta Quest 2.
No game files needed to build. The mod finds the game's classes at runtime.

## Install (no PC)

1. Open the **Releases** page on your Quest browser
2. Download **BenchInstaller.apk** → allow install from unknown sources
3. Launch **Bench Installer** from Unknown Sources
4. Tap **grant file access** → allow
5. Tap **INSTALL MOD**
6. Launch the game

You also need **LemonLoader** installed on the game once (patches it to load mods).
LemonLoader release: https://github.com/LemonLoader/MelonLoader/releases

## Use

Press **B** (right controller primary button) to toggle the menu.

**bind tab** — press `scan classes`. It lists every live component that has a
speed-ish float field and every component whose name looks hostile.
Click one to bind it. Nothing is hardcoded.

**move tab** — speed slider, safe cap, instant toggle, long arms.
**phys tab** — wall bounce + friction. Low bounce and high friction is what feels
sticky; this does the opposite.
**esp tab** — draws bound monster types with distance.

Hit **save** so it survives a restart.

## Safe speed

On by default. Multiplier is capped at `safeSpeedMax` (1.35x) and eased toward the
target over ~12 frames, so a slider move never snaps the value in one tick.
Turn `safe` off to unlock 3.0x. That writes the raw value immediately and is much
more visible to server-side movement checks.

## Build locally

```powershell
dotnet build .\BenchMod\BenchMod.csproj -c Release
# -> BenchMod\bin\Release\BenchMod.dll
```

Two public NuGet packages, nothing else:

- `LavaGang.MelonLoader` — mod loader ABI
- `UnityEngine.Modules` — Unity 2021.3 reference assemblies

The game's own assemblies are never referenced at build time. Everything is
resolved by reflection when the mod runs.

## Build the installer APK

Needs Java 17 + Android SDK.

```powershell
cd Installer
gradle assembleRelease
# -> Installer\app\build\outputs\apk\release\app-release.apk
```

`DLL_URL` and `GAME_PACKAGE` are injected from environment variables. On GitHub
Actions they come from `GITHUB_REPOSITORY` and the `GAME_PACKAGE` repo variable.

## CI

Push to `main` → both artifacts build.
Push a tag `v1.0.0` → both files attach to the release.

Set the repo variable `GAME_PACKAGE` to the game's Android package name so the
installer's "open game" button works.

## Layout

```
BenchMod/BenchMod.cs        plugin source
BenchMod/BenchMod.csproj    build
Installer/                  one-tap Android installer
config/bench.json           example config
.github/workflows/build.yml CI: dll + apk + release
scripts/                    optional PC-side tooling
```

# BenchMod — Gorilla Tag (Quest)

Quest mod for Gorilla Tag: movement speed, extended arm reach, player ESP with monster tagging.

Built for **LemonLoader** (MelonLoader on Android). Ships as a `.dll` plugin. An APK is produced by
injecting that DLL into a LemonLoader-patched Gorilla Tag build.

## What it does

| Feature | Control | Notes |
|---|---|---|
| Speed | slider 1.0x – 3.0x | `maxSpeed` / `velocityLimit`, jump capped at 1.6x so terrain steps stay stable |
| Long arms | slider 1.0x – 2.2x | postfix on `VRRig.PostTick`, pushes hands outward from the head |
| Player ESP | toggle | name + distance, drawn through `Camera.main.WorldToScreenPoint` |
| Monster ESP | toggle | filters to infected rigs via `GorillaTagManager.IsInfected` |
| Menu | B / Y button | draggable IMGUI window |

Preferences persist through MelonLoader's preference system.

## Build

Gorilla Tag Quest is IL2CPP — the APK contains `libil2cpp.so` and `global-metadata.dat`, not
managed assemblies. LemonLoader generates the interop assemblies on the headset at first launch.
Those generated files are the build references.

```powershell
# 1. launch the LemonLoader-patched game once, sit at the menu ~30s, close it
# 2. pull the generated assemblies
.\scripts\fetch_refs.ps1 -FromDevice

# 3. build the plugin
dotnet build .\BenchMod\BenchMod.csproj -c Release
#    -> BenchMod\bin\Release\BenchMod.dll
```

Already have the assemblies on disk? `.\scripts\fetch_refs.ps1 -ManagedDir "C:\gt\Il2CppAssemblies"`

`refs/` is gitignored. Game assemblies are not redistributed here.

## Install (headset, on-device)

1. Install **LemonLoader** on the Quest.
2. Point it at your Gorilla Tag install and let it patch.
3. Push `BenchMod.dll` to `/sdcard/Mods/`.
4. Launch the game. The `BENCH` window appears in the top-left.

## Install (APK route)

```powershell
.\scripts\build_apk.ps1 `
  -Apk    "C:\path\to\GorillaTag-lemon.apk" `
  -ModDll ".\BenchMod\bin\Release\BenchMod.dll"
# -> dist\GorillaTag-lemon-bench.apk
```

`-Apk` must already contain the MelonLoader runtime. This script adds the plugin and re-signs; it does
not install the loader.

```powershell
adb uninstall com.AnotherAxiom.GorillaTag   # signing key changed
adb install -r .\dist\GorillaTag-lemon-bench.apk
```

## CI

`.github/workflows/build.yml` builds the DLL on every push.

- **DLL artifact** — needs `REFS_ZIP_URL` secret: a zip of `Assembly-CSharp.dll` plus the Unity modules.
- **APK artifact** — manual dispatch only, needs `GORILLA_APK_URL` secret: a LemonLoader-patched APK.
- **Release** — push a `v*` tag, the DLL is attached.

## Version drift

Game updates rename fields. Everything that touches the game is reflected and fails soft:

- `Player.Instance`, `maxSpeed`, `velocityLimit`, `jumpMultiplier` — `ResolvePlayerFields()`
- `VRRigCache.Instance.rigs` — falls back to a bounded `FindObjectsOfType<VRRig>()` (64 cap)
- `GorillaTagManager.IsInfected` / `currentInfected` — monster tagging disables itself if neither resolves

If speed stops working after an update, check the MelonLoader log for `Player.Instance not found`
and fix the field names in one place.

## Layout

```
BenchMod/BenchMod.cs      plugin source
BenchMod/BenchMod.csproj  build, references refs/
scripts/fetch_refs.ps1    pull game assemblies
scripts/build_apk.ps1     inject + sign APK
.github/workflows/        CI
```

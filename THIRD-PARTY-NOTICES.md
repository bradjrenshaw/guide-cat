# Third-Party Notices

Guide Cat redistributes the third-party components listed below, each under its own license.
Those licenses govern only the corresponding component, not Guide Cat. Every component is
redistributed unmodified.

---

## BepInEx 6.0.0-be.793

The mod loader that starts Guide Cat inside the game (`BepInEx/core/`, `winhttp.dll`,
`doorstop_config.ini`, `.doorstop_version` and the `dotnet/` folder in the game's folder). It is
the official build `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0` from
https://builds.bepinex.dev/projects/bepinex_be, built from commit
`dbc82f05b8ea34833de5b6a723eb60dd8398e0b1`.

- Copyright © the BepInEx contributors.
- Source: https://github.com/BepInEx/BepInEx
- License: **GNU Lesser General Public License 2.1 (LGPL-2.1)** -
  https://github.com/BepInEx/BepInEx/blob/master/LICENSE

That build bundles these components, each under its own license:

| Component | Files | License | Source |
|---|---|---|---|
| Unity Doorstop 4.6.0 | `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version` | LGPL-2.1 | https://github.com/NeighTools/UnityDoorstop |
| .NET Runtime 6.0.7 | `dotnet/` | MIT | https://github.com/dotnet/runtime |
| Il2CppInterop | `Il2CppInterop.*.dll` | LGPL-3.0 | https://github.com/BepInEx/Il2CppInterop |
| Cpp2IL | `Cpp2IL.Core.dll`, `LibCpp2IL.dll`, `StableNameDotNet.dll`, `WasmDisassembler.dll` | MIT | https://github.com/SamboyCoding/Cpp2IL |
| HarmonyX | `0Harmony.dll` | MIT | https://github.com/BepInEx/HarmonyX |
| MonoMod | `MonoMod.*.dll` | MIT | https://github.com/MonoMod/MonoMod |
| Mono.Cecil | `Mono.Cecil*.dll` | MIT | https://github.com/jbevain/cecil |
| AsmResolver | `AsmResolver*.dll` | MIT | https://github.com/Washi1337/AsmResolver |
| AssetRipper.Primitives, AssetRipper.CIL | `AssetRipper.*.dll` | MIT | https://github.com/AssetRipper |
| Iced | `Iced.dll` | MIT | https://github.com/icedland/iced |
| Disarm | `Disarm.dll` | MIT | https://github.com/SamboyCoding/Disarm |
| Capstone.NET (with the Capstone engine) | `Gee.External.Capstone.dll` | MIT (Capstone: BSD 3-Clause) | https://github.com/9ee1/Capstone.NET |
| Dobby | `dobby.dll` | Apache-2.0 | https://github.com/jmpews/Dobby |
| SemanticVersioning | `SemanticVersioning.dll` | MIT | https://github.com/adamreeve/semver.net |

The first time the game starts with the loader installed, BepInEx itself downloads Unity's base
libraries for the game's Unity version from https://unity.bepinex.dev and generates the game's
interop assemblies (`BepInEx/unity-libs/`, `BepInEx/interop/`). Guide Cat does not ship those.

---

## Prism 0.18.3

Native screen-reader / TTS abstraction library (`prism.dll`), used for speech output.

- Copyright © the Prism authors.
- Source: https://github.com/ethindp/prism
- License: **Mozilla Public License 2.0 (MPL-2.0)** - https://mozilla.org/MPL/2.0/

`prism.dll` is redistributed unmodified. Under the MPL-2.0, the corresponding source
code is available from the repository linked above. Prism in turn incorporates:

- **simdutf** - Apache-2.0
- **NVDA Controller Client** RPC definitions (and generated stubs) - originally
  LGPL-2.1, relicensed to MPL-2.0 by the Prism project with permission
- **SAPI bridge** and the `range_convert` helpers - credited to the
  [NVGT](https://github.com/samtupy/nvgt) project

Full license texts for Prism and its bundled components are in the `LICENSES/`
directory of the Prism repository.

---

## Loadstar

Speech and low-latency audio library (`loadstar.dll`), which drives Prism.

- Copyright © 2026 Bradley Renshaw.
- Source: https://github.com/bradjrenshaw/loadstar
- License: **MIT.** It vendors [miniaudio](https://miniaud.io) (public domain or MIT No Attribution).

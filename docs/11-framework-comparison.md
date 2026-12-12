# 11 — Comparison with Other HashLink Modding Frameworks

DCCM is not the only way to mod a HashLink/Haxe game. This page compares it with two
other public frameworks that target the same runtime:

- **hlmod** — a generic HashLink modding framework scripted in Python.
- **HLX** — a native HashLink mod-injection framework whose mods are written in Haxe.

> This comparison reflects the projects' public documentation as of 2026-12. These
> frameworks evolve quickly; check their repositories for the current feature set.

## 1. At a Glance

| Aspect | DCCM | hlmod | HLX |
|---|---|---|---|
| Primary intent | Full modding framework for **Dead Cells** | **Generic** HashLink modding, any HashLink game | **Generic** HashLink mod injection, any HashLink game |
| Mod language | C# (.NET 11) | Python | Haxe |
| Framework core | C# + C/C++ bridge (`modcorenative`) hosting `libhl` | Python over the HL C API + `crashlink` bytecode library | C kernel (`hlx-boot`) + Haxe loader (`hlx-loader`) + Haxe haxelib (`hlx-runtime`) |
| Tooling language | C# (`DCCMTool`, MDK, `GameRes.Core`) | Python (`crashlink`, stubs, `res.py`) | C#/.NET (`hlx-toolkit`: parser, analysis, decompiler, viewer, GUI, gamelib generator) |
| Game scope | Steam + GOG Dead Cells; `hlboot.dat` specific | Installs into a game; `dcmod` base library for Dead Cells | Per-game generated `gamelib`; e.g. Farever |
| License | MIT | Not declared in repository metadata | MIT (`hlx-core`, `hlx-toolkit`) |

## 2. Runtime and Interop Model

- **DCCM** loads the .NET runtime into the game process and starts the HashLink VM from
  managed code. `HashlinkSharp` marshals objects/closures across the boundary; `HaxeProxy`
  wraps HL values as C# proxies; `GameProxy` is a C# assembly generated from the game's
  bytecode. This gives strongly typed C# mods but adds a marshaling boundary, GC interplay,
  and thread-registration rules.
- **hlmod** drives the HL C API from Python. Mods are Python modules; `crashlink` models
  bytecode types at runtime. The pitch is low ceremony, fast iteration and live
  introspection (file-watcher hot reload, a TCP REPL), at the cost of dynamic typing and
  Python-to-HL marshaling performance.
- **HLX** keeps mods in the game's own language: Haxe. A minimal native kernel patches
  machine code and exposes reflection primitives; a Haxe loader owns the patch registry and
  dispatch; mods compile to `.hl` and are loaded from `hlx/mods/`. Typed `gamelib` wrappers
  are generated offline from `hlboot.dat`, so mod authors reference game classes and methods
  by name without findexes or offsets.

## 3. Hooking and Patching

| Capability | DCCM | hlmod | HLX |
|---|---|---|---|
| Hook a HL function by name | Yes (`HashlinkHooks.CreateHook(type, proto, delegate)`) | Yes (`hook()` by name) | Yes (`@:hlx.prefix` / `@:hlx.postfix` by name) |
| Typed hook facades | Generated `Hook_*` classes from bytecode | Stub generation | Generated `gamelib` externs |
| Native function hooks | `NativeHooks` (MonoMod.Core detours) | x86-64 inline detour for `@:hlNative` | Native kernel patches machine code |
| Hook chaining / composition | HL hook chain + MonoMod/Harmony detours | Composable hooks sharing one chain | Patch registry + dispatch in `hlx-loader` |
| Harmony-style prefix/postfix | Via HarmonyX → `HashlinkFunctionPatcher` | Prefix/postfix sharing the `hook()` chain | Native `@:hlx.prefix` / `@:hlx.postfix` |
| Runtime bytecode editing | `IOnModifyingHlCode` + `HlFunctionPatcher` / `HlRawFunctionPatcher` / `HlCursor` | Bytecode model via `crashlink`; mid-function opcode patching on roadmap | Mod side is prefix/postfix; toolkit reads/writes/decompiles bytecode offline |
| Declarative bytecode mixins | `HlMixin`: `[HlInject]`, `[HlOverwrite]`, `[HlPatch]` | — | — |
| Hot reload / live editing | Not built in; mods load at startup | File-watcher hot reload + REPL | Not described in README |

Notes:

- DCCM's two runtimes (managed + HL) mean hooks can be expressed at several levels: HL
  function entry (`HashlinkHooks`), native detour (`NativeHooks`), Harmony patch
  (`HashlinkFunctionPatcher`), or load-time bytecode rewrite (`HlMixin`). See
  [06-hook-system.md](06-hook-system.md) and [07-patch-system.md](07-patch-system.md).
- hlmod's roadmap explicitly lists deep `crashlink` integration (realtime bytecode poking,
  mid-function opcode patching) and generic `hxbit` save hooks as not yet done, while
  `dcmod` already covers Dead Cells startup, CDB, localisation, save events and a weapon
  registry.
- HLX's C# toolkit is a strong offline toolchain (byte-identical HLB reader/writer,
  control-flow analysis, decompiler, Haxe emitter, gamelib generator); it is not a runtime
  bytecode-patch API for mods.

## 4. Game-Content Tooling

| Capability | DCCM | hlmod | HLX |
|---|---|---|---|
| Bytecode parse / write | `HashlinkNET.Bytecode` | `crashlink` | `HLX.Core` (byte-identical round trip) |
| Bytecode decompile | Pseudocode DLLs for debugging | — | `HLX.Decompiler` / `HLX.Viewer` / `HLX.App` |
| CDB (`data.cdb`) | `CDBManager` + `GameRes.Core` | `dcmod` / `heaps.cdb` | Not in core README |
| `.pak` / atlas | `FsPak`, `AtlasRefresherModule`, `GameRes.Core` | `heaps` overlay + `res.py` | Not in core README |
| Save serialization | `SaveManager` + `HxbitModule` | `hxbit` hooks on roadmap | App-defined |
| Mod SDK | MDK NuGet + MSBuild targets + `DCCMTool` | `crashlink`, stubs, installer | `hlx-runtime` haxelib + `hlx-toolkit` tools |
| Distribution | Steam Workshop / `coremod/mods` | Mod folder + graphical installer | `hlx/mods`, deploy scripts |

## 5. Trade-offs

**DCCM strengths**

- Deepest Dead Cells integration: CDB, pak, atlas, save/hxbit, menus, assets, achievements.
- Strong typing end-to-end: generated `GameProxy`, `HaxeProxy`, typed `Hook_*` classes.
- Multiple complementary patch levels (function hooks, native detours, Harmony, bytecode
  mixins) with a documented lifecycle and event bus.
- Mature build/CI/release pipeline and a mod SDK.

**DCCM costs**

- Scope is Dead Cells; generalizing to other HashLink games is non-trivial.
- The .NET ↔ HL boundary brings marshaling, GC and thread-alignment constraints.
- Heavier runtime footprint than a thin native injector.

**hlmod strengths**

- Generic across HashLink games with very fast iteration (hot reload, REPL).
- Python's metaprogramming makes dynamic HL types and live inspection natural.
- Low install/build ceremony; strong for experimentation and tooling scripts.

**hlmod costs**

- Dynamic typing and Python marshaling overhead.
- Some deep capabilities (mid-function opcode patching, generic hxbit hooks) are still
  roadmap; game coverage depends on base libraries like `dcmod`.

**HLX strengths**

- Mods stay in Haxe, matching the game's own language and idioms.
- Generated typed `gamelib` removes findex/offset bookkeeping.
- Clean separation: tiny native kernel, Haxe loader, compile-time runtime, offline tooling.
- Excellent offline bytecode analysis/decompilation toolchain.

**HLX costs**

- Requires the Haxe toolchain and a Windows/MSVC build for the native kernel.
- Mod-side patching centers on prefix/postfix by name; arbitrary in-function bytecode edits
  are not the documented model.
- Less in-process game-content tooling (CDB/pak/save) than DCCM.

## 6. Choosing a Framework

- **Modding Dead Cells with C#** and you want typed access, CDB/pak/save tooling and a full
  lifecycle/event system → **DCCM**.
- **Modding an arbitrary HashLink game** and you value rapid scripting, live REPL and hot
  reload over static typing → **hlmod**.
- **Modding a HashLink game in Haxe** with generated typed wrappers and a lightweight
  native injector → **HLX**.
- **Building tooling** (bytecode inspection, decompilation, wrapper generation) → HLX's
  toolkit and DCCM's `HashlinkNET.*` / `DCCMTool` are both useful references.

## 7. Sources

- DCCM: <https://github.com/dead-cells-core-modding/core>
- hlmod: <https://github.com/N3rdL0rd/hlmod>
- HLX core: <https://github.com/hlx-framework/hlx-core>
- HLX toolkit: <https://github.com/hlx-framework/hlx-toolkit>

Descriptions of hlmod and HLX above are paraphrased from their public READMEs; where a
feature is listed as roadmap or is absent from the documentation, it is marked accordingly.

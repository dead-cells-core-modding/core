# 02 · Layering and Boot Sequence

This document covers DCCM's **static layering** (which assemblies exist and what each does)
and its **dynamic timeline** (what happens from process start to the game main loop). Once
you understand both maps, every subsequent subsystem can be located within them.

---

## 1. Assembly Layers

```
┌──────────────────────────────────────────────────────────────────────┐
│ Host layer (NativeAOT / launch shells)                                │
│   DeadCellsModding.exe   SteamStartShell   GOGStartShell               │
│   DCCMShell.dll                                                       │
├──────────────────────────────────────────────────────────────────────┤
│ Framework layer (managed)                                             │
│   ModCore          : modules/events/hooks/patches/storage/menu/serialization │
│   ModCore.Common   : EventSystem, collections, storage abstractions, ContextConfig │
│   ModCore.Native   : P/Invoke, native detours, asm bridge stubs, GC/TLS bridge    │
│   ModCore.Desktop  : desktop IPlatformUtils/ISplashUtils/IPakUtils/ITextUtils/IFileUtils/IOptionsWidgetUtils implementations + desktop modules │
│   ModCore.Mobile   : mobile IPlatformUtils/ISplashUtils/IPakUtils/ITextUtils/IFileUtils/IOptionsWidgetUtils implementations + mobile modules │
│   ModCore.Assets   : asset bundling (requires MDK)                    │
├──────────────────────────────────────────────────────────────────────┤
│ Bridge layer (Hashlink interop)                                       │
│   HashlinkSharp        : HL VM bridge (objects/types/closures/marshaling/callbacks) │
│   HashlinkNET.Bytecode : hl bytecode reader/writer + editor (HlFunctionPatcher) │
│   HashlinkNET.Compiler : HlCode → GameProxy.dll code generation       │
│   HaxeProxy            : runtime proxy binding, inheritance, dynamic invocation │
├──────────────────────────────────────────────────────────────────────┤
│ Generated artifacts / game side                                       │
│   GameProxy.dll (dc.*) : strongly typed C# proxies generated from HL types │
│   hlboot.dat           : game bytecode                                │
├──────────────────────────────────────────────────────────────────────┤
│ Native layer (C/C++)                                                  │
│   modcorenative.dll/.so : native bridge, links libhl, provides TLS/GC/longjmp │
│   libhl / hljit         : original Hashlink VM + JIT                  │
│   hdlls                 : Steam/GOG/SDL and other HL native modules   │
└──────────────────────────────────────────────────────────────────────┘
```

### Assembly dependency direction

```
DeadCellsModding → DCCMShell → ModCore.Desktop → ModCore
ModCore.Mobile → ModCore            (mobile host reference, loaded by name on Android)
ModCore → ModCore.Common, ModCore.Native, HashlinkSharp, HaxeProxy,
          HashlinkNET.Bytecode, HashlinkNET.Compiler
HashlinkSharp → ModCore.Native, ModCore.Common, HashlinkNET.Bytecode
HaxeProxy → HashlinkSharp, ModCore.Common

`ModCore.Desktop` and `ModCore.Mobile` reference `ModCore` and their own
`GameProxy` flavour (`desktop` / `mobile`). `ModCore` only references the `all`
flavour and declares the platform interfaces in the `ModCore.Abstractions` namespace.
```

Note that `ModCore.Common` does **not** depend on any concrete VM implementation; it only
contains the event bus, collections, and context config. This lets `HashlinkSharp` use it
in reverse (e.g. `HashlinkThread` listens to GC via `IOnBeforeGCMark`).

## 2. Key Types

| Name | Location | Purpose |
|---|---|---|
| `Startup` | `ModCore/Startup.cs` | Game entry point; loads bytecode and initializes the VM |
| `Core` | `ModCore/Core.cs` | Framework init, core module loading, main-thread checks |
| `Module<T>` / `CoreModule<T>` | `ModCore/Module.cs`, `Modules/CoreModule.cs` | Module and core-module base classes |
| `EventSystem` | `ModCore.Common/Events/EventSystem.cs` | Event bus |
| `HashlinkVM` | `ModCore/Modules/HashlinkVM.cs` | Owns libhl, VM-ready, native resolution |
| `HaxeProxyGeneratorModule` | `ModCore/Modules/Internals/` | GameProxy generation/cache/loading |
| `HashlinkHooks` | `ModCore/Modules/HashlinkHooks.cs` | HL function hook facade |
| `HashlinkHookManager` | `ModCore/Hooks/HashlinkHookManager.cs` | Per-function hook chain |
| `HashlinkFunctionPatcher` | `ModCore/Hooks/HashlinkFunctionPatcher.cs` | Harmony/MonoMod bridge |
| `NativeHooks` | `ModCore/Modules/NativeHooks.cs` | Native function detours |
| `Native` | `ModCore.Native/Native.cs` | Native bridge abstract base + platform backends |

## 3. Process Boot Timeline

### 3.1 Host stage

1. `deadcells.exe` (`SteamStartShell`) performs Workshop sync / self-update, then launches
   `DeadCellsModding.exe`.
2. `DeadCellsModding` is a NativeAOT program that uses `nethost` to locate the .NET runtime
   and load `DCCMShell.dll`.
3. `Shell.StartFromShell` (`DCCMShell/Shell.cs`) handles environment variables (additional
   assemblies, wait-for-debugger, parent-process lifetime, `--no-mods`), optionally enables
   the error reporter, then calls `Startup.StartGame()`.

### 3.2 Framework initialization

`Startup.StartGame()` (`ModCore/Startup.cs:46`):

1. `ContextConfig.SetReadonly()` — lock startup configuration.
2. `LogInitializer.InitializeLog()` — initialize Serilog.
3. Print the banner (if console output is enabled).
4. `Core.Initialize()` (`Core.cs:90`):
   - hook `AssemblyResolve`, register the code-page encoding provider;
   - set `DCCM_CoreLoaded=true`;
   - `InitializeNative()` to set up the native bridge;
   - log runtime/version/config;
   - hook `ProcessExit` (broadcast `IOnSaveConfig` on exit);
   - `LoadCoreModules(Preload)` to instantiate preload core modules;
   - `BroadcastEvent<IOnCoreModuleInitializing>()`.
5. Broadcast `IOnFindingHlboot`; desktop `HlbootModule` handles it with `hlboot.dat`
   (or `DCCM_HLBOOT_PATH`, `hlbcOverride`, or extracting it from `deadcells_gl.exe`).
   On Android, `ModCore.Mobile`'s `HlbootMobileModule` handles the same event using
   the game's HL/C `libnative-lib.so` from `mobile_native` staged as
   `<CurrentNativeRoot>/libnative-lib.so`; see [12-mobile.md](12-mobile.md).
6. `Native.InitializeCore()` + `Native.InitializeGame(codeData, out ctx)` to start the HL VM.
7. Broadcast `IOnStartGame`.

### 3.3 VM and proxy loading

The internal order of `Native.InitializeGame` (`ModCore.Native/Native.cs`) is roughly:

```
hl_global_init → hl_code_read (raises IOnCodeLoading) → hl_sys_init
→ hl_register_thread → hl_module_alloc (Hook_hl_module_alloc)
→ hl_module_init → broadcast IOnNativeVMReady
```

Where:

- **`IOnCodeLoading`** (`[Event(true)]`) is raised inside `Hook_hl_code_read`.
  `HaxeProxyGeneratorModule` parses the bytecode here, generates/loads `GameProxy.dll` as
  needed, broadcasts `IOnGameProxyLoaded`, broadcasts `IOnModifyingHlCode` (mixins take
  effect here), and finally hands the modified bytecode `code.ToBytes()` back to the VM.
- **`IOnNativeVMReady`** is captured by `HashlinkVM`, which then broadcasts
  `IOnHashlinkVMReady`. Receivers run in priority order: `HashlinkVM` (priority `-1000`)
  calls `HashlinkMarshal.Initialize(Context->m, code)` first; then
  `HaxeProxyGeneratorModule` (priority `10000`) calls
  `HaxeProxyManager.Initialize(proxyAssembly)`, `LoadCoreModules(Normal)`, and broadcasts
  `IOnAdvancedModuleInitializing`.

> Key point: **mod instances are constructed at `IOnGameProxyLoaded`** (by which time
> `GameProxy` is loaded, so mod types can reference `dc.*`), but a mod's `Initialize()` is
> deferred to `IOnBeforeGameInit`. This guarantees mod event receivers are registered before
> `IOnModifyingHlCode`.

### 3.4 Game main loop and lifecycle events

`GameBootModule` (`Modules/Internals/Game/GameBootModule.cs`) hooks the generated
`Hook__Boot` / `Hook_Boot` and translates game callbacks into framework events:

| Game callback | Framework event |
|---|---|
| `_Boot.main` (before Haxe entry) | `IOnBeforeGameInit` |
| `Boot.init` (window created) | `IOnGameInit` |
| `Boot.endInit` (init finished) | `IOnGameEndInit` |
| `Boot.update(dt)` | `IOnFrameUpdate(dt)` |
| `hl_sys_exit` | `IOnSaveConfig` + `IOnGameExit` |

The `Game` module (`Modules/Game.cs`) additionally hooks `Hook_Hero.init/dispose` and
`Hook_Boot.mainLoop/render/forceRender`, handling Hero lifecycle events and per-frame
flushing of the `SynchronizationContext`.

## 4. Full Timeline (condensed)

```
Shell.StartFromShell
  └─ Startup.StartGame
       ├─ ContextConfig.SetReadonly
       ├─ LogInitializer
       ├─ Core.Initialize
       │    ├─ LoadCoreModules(Preload)
       │    └─ Broadcast IOnCoreModuleInitializing
       ├─ Broadcast IOnFindingHlboot
       │    └─ HlbootModule (default finder)
       ├─ Native.InitializeGame
       │    ├─ hl_code_read
       │    │    └─ Broadcast IOnCodeLoading (ref bytes)
       │    │         ├─ generate/load GameProxy (cached)
       │    │         ├─ Broadcast IOnGameProxyLoaded  ← construct Mod instances
       │    │         └─ Broadcast IOnModifyingHlCode ← mixins rewrite bytecode
       │    ├─ hl_module_init
       │    └─ Broadcast IOnNativeVMReady
       │         └─ HashlinkVM → Broadcast IOnHashlinkVMReady
       │              ├─ HashlinkMarshal.Initialize
       │              ├─ HaxeProxyManager.Initialize
       │              ├─ LoadCoreModules(Normal)
       │              └─ Broadcast IOnAdvancedModuleInitializing
       │                   ├─ Game hooks mainLoop/render/Hero
       │                   └─ GameBootModule hooks Boot
       └─ Broadcast IOnStartGame
            └─ GameStartup → run Haxe entry
                 ↓ game runs
            IOnBeforeGameInit → IOnGameInit
            → IOnGameEndInit → IOnFrameUpdate every frame
                 ↓
            hl_sys_exit → IOnSaveConfig + IOnGameExit
```

## 5. Output Layout

Build artifacts live under `bin/core/`:

```
bin/core/
├── host/startup/   DeadCellsModding.exe + platform shells (deadcells.exe)
├── host/           ModCore.dll, DCCMShell.dll, HashlinkSharp.dll, GameProxy.dll ...
├── mdk/            MDK toolchain (install.ps1, ref/, bin/, tools/)
└── native/<platform>/  modcorenative, libhl, hljit, hdlls, goldberg, mesa-d3d12
```

`FolderInfo` (`ModCore.Common/Storage/FolderInfo.cs`) centralizes these paths.
`FolderInfo.GameRoot` / `Config` / `Mods` / `Cache` / `CurrentNativeRoot` etc. are the
canonical disk entry points; do not hard-code paths.

`mobile_native/` is not a build-output directory. It is the user-provided input directory
holding the Android game's HL/C `libnative-lib.so` (for example
`mobile_native/bilibili_3.5.17.so`). `GenerateMobileHlboot` turns each `mobile_native/*.so`
into `hlboots/mobile/<name>.dat`; those metadata hlboots produce the mobile `GameProxy`,
and the same `.so` is staged as `CurrentNativeRoot/libnative-lib.so`, patched by
`HlbootMobileModule`, and loaded by the Android host. Unlike `bin/core/native/android-arm64/`,
which contains DCCM's own native runtime and hdlls, `mobile_native/` is the source of the
game code itself. See [12-mobile.md](12-mobile.md).

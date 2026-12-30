# DCCM Core Developer Documentation

This directory targets **core developers of the DeadCellsCoreModding (DCCM) framework
itself**, not ordinary mod authors. If you only want to write a C# mod, start with the
mod-authoring guide; here we discuss how the framework boots, how it is layered, how it
talks to the Hashlink VM, and how to extend events, hooks, and bytecode patches.

> Version baseline: `<Version>` in `Directory.Build.props` (currently `35.16.1`).
> Target framework: `.NET 11` (`net11.0`, `runtime-async=on`).

## Suggested Reading Order

| # | Document | Contents |
|---|---|---|
| 1 | [01-design-philosophy.md](01-design-philosophy.md) | Design philosophy, boundaries, trade-offs |
| 2 | [02-architecture.md](02-architecture.md) | Layering, assembly responsibilities, boot sequence |
| 3 | [03-module-system.md](03-module-system.md) | Modules, lifecycle registration, priorities |
| 4 | [04-event-system.md](04-event-system.md) | Interface-based publish/subscribe event bus |
| 5 | [05-hashlink-interop.md](05-hashlink-interop.md) | Hashlink interop: marshaling, proxies, closures, threads |
| 6 | [06-hook-system.md](06-hook-system.md) | Runtime hooks: Hashlink function hooks and native hooks |
| 7 | [07-patch-system.md](07-patch-system.md) | Bytecode mixins, bytecode editing, Harmony/MonoMod integration |
| 8 | [08-native-interop.md](08-native-interop.md) | Native bridge, asm stubs, cross-boundary exceptions |
| 9 | [09-mod-loading-and-storage.md](09-mod-loading-and-storage.md) | Mod loading, Config, SaveData, Hxbit |
| 10 | [10-lifecycle-reference.md](10-lifecycle-reference.md) | Lifecycle timeline and event reference |
| 11 | [11-framework-comparison.md](11-framework-comparison.md) | Comparison with other HashLink modding frameworks (hlmod, HLX) |
| 12 | [12-mobile.md](12-mobile.md) | Android mobile path and the `mobile_native` game-code input |

## Glossary

| Term | Meaning |
|---|---|
| **HL / Hashlink** | The Haxe runtime VM used by Dead Cells |
| **hlboot.dat** | The compiled Hashlink bytecode shipped with the game |
| **GameProxy** | The C# proxy assembly generated from bytecode by `HashlinkNET.Compiler` (namespace usually `dc.*`) |
| **HaxeProxy** | The runtime library that wraps HL objects as C# proxy objects |
| **Core Module** | Built-in framework service, derives from `CoreModule<T>` and carries `[CoreModule]` |
| **Mod** | Third-party mod, derives from `ModBase` |
| **Mixin** | Bytecode-level inject/overwrite patch (`HlMixin`) |
| **Hook** | Runtime function-entry redirection (HL function or native function) |
| **`mobile_native`** | User-provided Android game-code input directory (`libnative-lib.so`); source for mobile metadata hlboots and the loaded game code |

## The One Mental Model That Matters

DCCM hosts **two worlds inside one process**:

```
        .NET world                        Hashlink/Haxe world
  ┌────────────────────┐            ┌──────────────────────┐
  │ ModCore / Mods     │  GameProxy │  hlboot.dat bytecode  │
  │ DCCMShell          │ ◀────────▶ │  HL GC / objects /    │
  │ HashlinkSharp      │  marshal   │  closures / Haxe types│
  └────────────────────┘  / callback└──────────────────────┘
                 ▲                              ▲
                 └──────── modcorenative ───────┘
                         (C/C++ bridge + libhl)
```

Before changing the framework, always ask: **which side does this change live on? How is
data marshaled across the boundary, how are threads aligned, and how do exceptions
propagate?** The following documents are organized around this line.

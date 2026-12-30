# 01 · Design Philosophy

DCCM's goal is to **inject managed .NET code into Dead Cells' Hashlink runtime without
modifying the shipped game files or recompiling the Haxe source, while exposing stable,
composable, type-safe extension points.**

This chapter explains why the framework is layered the way it is, why several different
ways of "changing the game" coexist, and the principles behind those trade-offs.

---

## 1. In-process injection, not replacement or decompilation

Dead Cells runs on the Hashlink VM (Haxe's bytecode runtime). DCCM does not patch the game
executable; it replaces the launcher shell:

```
deadcells.exe (SteamStartShell) ──► DeadCellsModding.exe (NativeAOT)
                                     └─ nethost loads the .NET runtime
                                        └─ DCCMShell.dll → Startup.StartGame()
```

This yields three benefits:

- **Store-agnostic**: Steam / GOG share the same managed logic; only the launcher shell
  differs.
- **Update-friendly**: managed assemblies ship under `bin/core/host`, so logic updates do
  not touch the game install.
- **Symbiosis with HL**: the game's own `hlboot.dat` still runs on the original Hashlink
  VM rather than a second execution engine (see the "Single JIT execution path" rule in
  `AGENTS.md`).

## 2. Everything is designed around boundaries

Most of DCCM's complexity comes from the `.NET ↔ Hashlink ↔ native` boundaries. The design
deliberately concentrates them into a few components:

| Boundary | Component | Responsibility |
|---|---|---|
| Managed ↔ Hashlink objects | `HashlinkSharp` (`HashlinkMarshal`) | Marshaling of objects/values/arrays/closures and reverse wrapping |
| Managed ↔ Hashlink types | `HaxeProxy` + generated `GameProxy` | Turn Haxe types into strongly typed C# types |
| Managed ↔ native C | `ModCore.Native` | P/Invoke, native detours, static asm bridge stubs |
| Game code ↔ extension points | `EventSystem` / hooks / mixins | Let mods intervene at the right time and in the right way |

The rule is: **boundary code is centralized and single-sourced; business code only talks to
the higher-level abstractions.** For example, every HL object reference goes through
`HashlinkObjPtr` / `HashlinkObj`, every event goes through `EventSystem`, and mods should
never write their own `DllImport` calls against libhl.

## 3. Two module families, not one

The framework deliberately distinguishes "built-in services" from "third-party mods":

- **Core Module** (`CoreModule<T>` + `[CoreModule]`): framework services compiled into
  `ModCore`, instantiated by `Core.LoadCoreModules` as `Preload` / `Normal` / `Important`.
- **Mod** (`ModBase`): third-party mods, discovered from `coremod/mods/` via `modinfo.json`.

Both derive from `Module` and auto-register as event receivers, but they have different
lifecycles and trust levels. Framework modules can be disabled precisely with
`DCCM_DISABLE_CORE_MODULES`; mods have their own discovery/dependency/version-check flow.
The two never contaminate each other.

## 4. Events first: subscribe before you hook

There are four ways to "change the game", from lightest to heaviest. DCCM encourages the
lightest one that works:

| Weight | Mechanism | Use when |
|---|---|---|
| Lightest | **Events** (`EventSystem`) | Lifecycle notifications, read-only pre/post processing, data collection |
| Light | **Hashlink function hook** | Intercept a specific HL function, rewrite args/returns |
| Medium | **Harmony / MonoMod** | Use a mature patching library on `GameProxy` methods |
| Heavy | **Bytecode mixin** | Rewrite function bodies before VM load, inject instruction-level code |

Events are **declarative, lifecycle-aligned, and composable**; hooks change the call chain
and require careful handling of `orig` and calling conventions; mixins rewrite bytecode
directly—most powerful but riskiest. If an event can solve it, do not escalate to a hook.

## 5. Hooks must be composable and reversible

Runtime hooks obey these constraints:

- Every hook receives an `orig` (the original implementation) and **should call it by
  default**, forming a wrapping chain.
- Multiple hooks compose in a deterministic order and can be `Enable()`d / `Disable()`d
  at any time.
- Hook signatures are **generated automatically** from the target function type (see
  `HashlinkHookManager.CreateDelegateAdapt` and the generated `Hook_*` classes), avoiding
  hand-written calling-convention mistakes.

## 6. Type safety first: GameProxy generation + caching

Reflecting HL functions by string name is fragile. DCCM instead:

1. Parses `hlboot.dat` into `HlCode`.
2. Compiles every HL type/function into C# proxy types (`GameProxy`) with
   `HashlinkNET.Compiler`.
3. Binds HL type indices to CLR types both ways at runtime via `HaxeProxyManager`.

As a result, mod code can call `dc.en.Hero`, `dc.tool.Weapon`, etc., instead of
`FindFunction("tool.$Weapon", "create")`. The cost is generation time, so hashes drive a
cache (`proxyCache` / `hlbootCache` in `HaxeProxyGeneratorModule`); regeneration only
happens when the bytecode or version changes.

## 7. Failure isolation and diagnosability

- **Module-boundary exception capture**: one mod failing to initialize must not take down
  the others; the framework `try/catch`es per item in `DefaultModLoader` and elsewhere and
  logs.
- **Structured logging**: Serilog throughout, with structured fields
  (`Logger.Information("... {name}", x)`).
- **Error reporting**: `DCCMShell.Reporting` shows an error report when the console is
  redirected / no debugger is attached.
- **Reproducible caches**: hash metadata on `hlboot.dat` and `GameProxy.dll` pins problems
  to a specific bytecode.

## 8. Thread model: main thread plus controlled HL threads

Hashlink objects and GC are thread-bound. The framework's conventions:

- `Core.MainThread` records the first initializing thread; `Core.ThrowIfNotMainThread()`
  enforces it.
- Every managed thread entering HL must call `HashlinkMarshal.EnsureThreadRegistered()`.
- `Game.SynchronizationContext` posts background work to the game main loop.
- Native callbacks (HL → C#) and managed calls (C# → HL) coordinate GC with
  `hl_blocking(true/false)`.

## 9. Extensible without forking

The framework exposes extension points (event interfaces, `[CoreModule]`,
`IOnResolveNativeLib`, etc.) so core developers **add capabilities** rather than
**rewrite existing paths**. A new lifecycle stage is a new event interface + a
`BroadcastEvent` at the right place; a new low-level capability is a new module with a
deterministic slot in `ModulePriorities`. This minimizes merge conflicts and regression
surface across version upgrades.

---

## Red Lines (confirm these before modifying the core)

1. **Do not introduce a second bytecode execution path.** Game bytecode only runs through
   the Hashlink JIT; the managed ↔ native bridge uses static assembly stubs, and
   `HashlinkNET` pseudocode output is debug-only.
2. **Do not P/Invoke libhl directly from mod/business code.** Go through `HashlinkSharp`
   and `ModCore.Native`.
3. **Do not touch HL objects from arbitrary threads.** Register the thread first or use
   `Game.SynchronizationContext`.
4. **Do not swallow exceptions in events without logging.** At minimum
   `Logger.Error(ex, ...)`.
5. **Do not copy-paste boundary logic.** Boundary logic should have exactly one
   implementation point.

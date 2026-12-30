# 03 · Module System

DCCM's module system unifies "framework services" and "third-party mods" under the same base
class and event-registration mechanism, while distinguishing trust level and lifecycle via
`[CoreModule]` and `ModBase`. This document covers the types, loading stages, priorities, and
extension patterns.

---

## 1. Type Hierarchy

```
IEventReceiver                 (ModCore.Common/Events/IEventReceiver.cs)
   └─ Module                   (ModCore/Module.cs)     — auto-registers as an event receiver
        ├─ Module<TModule>      — singleton Instance + static Logger
        │    └─ CoreModule<T>   — framework core module (with [CoreModule])
        └─ ModBase             — third-party mod (primary ctor receives ModInfo)
```

### `Module`

- The constructor does two things: create the logger and call
  `EventSystem.AddReceiver(this)`.
- Defines `virtual int Priority => 0` (default comes from `IEventReceiver`).

```csharp
public abstract class Module : IEventReceiver
{
    public virtual int Priority => 0;
    public ILogger Logger { get; private set; }

    public Module()
    {
        Logger = Log.ForContext("SourceContext", GetType().Name);
        EventSystem.AddReceiver(this);
    }
}
```

### `Module<TModule>`

- Provides the singleton `TModule.Instance`.
- The constructor stores `this` in a static `instance` and guards against double
  instantiation.
- If the static instance is missing, `Instance` falls back to
  `EventSystem.FindReceiver<TModule>()`.

```csharp
public abstract class Module<TModule> : Module where TModule : Module<TModule>
{
    public static new ILogger Logger { get; } =
        Log.ForContext("SourceContext", typeof(TModule).Name);
    private static TModule? instance;

    public Module()
    {
        if (instance != null && instance != this)
            throw new InvalidOperationException(...);
        instance = (TModule)this;
    }

    public static TModule Instance => instance ??= EventSystem.FindReceiver<TModule>()
        ?? throw new NullReferenceException(...);
}
```

> Note: the singleton is not thread-safe magic. Modules should be constructed on the main
> thread only.

### `CoreModule<TModule>`

- Merely a marker base class with an `internal` constructor; classification is driven by
  the `[CoreModule]` attribute.

```csharp
[Flags] public enum SupportOSKind
{
    Windows = 1, Linux = 2, Android = 4,
    Desktop = Windows | Linux
}

[AttributeUsage(AttributeTargets.Class)]
internal class CoreModuleAttribute(CoreModuleKind kind,
    SupportOSKind supportOS = (SupportOSKind)(-1)) : Attribute
{
    public CoreModuleKind Kind { get; }
    public SupportOSKind SupportOS { get; }

    public enum CoreModuleKind { Normal = 1, Preload = 2, Important = 4 }
}
```

- `Kind` is `[Flags]`: a module can be `Preload | Important`.
- `SupportOS` defaults to `-1` (all bits) and is `&`-checked against the current OS.
- `Important` modules are still loaded under `ContextConfig.noModsMode` (`--no-mods`);
  normal core modules are skipped.

## 2. Core Module Loader

`Core.LoadCoreModules(kind)` (`Core.cs`):

1. Reads `DCCM_DISABLE_CORE_MODULES` (`;`-separated, full or short type name) for precise
   disabling.
2. Computes the OS flag for the current platform, or uses `DCCM_FORCE_PLATFORM` when set.
3. Iterates every non-dynamic assembly in the current `AppDomain` that references
   `ModCore` (the core assembly itself, `ModCore.Desktop`, `ModCore.Mobile` and other
   core add-ins) and `Activator.CreateInstance`s any type satisfying **all** of:
   - non-null, a `Module` subclass, non-abstract;
   - carries `[CoreModule]`;
   - `(attr.Kind & kind) == kind` (matches the current loading stage);
   - under `noModsMode`, must be `Important`;
   - `(attr.SupportOS & os) != 0`.

Before the first stage, `Core.Initialize` loads `ModCore.Desktop` or `ModCore.Mobile`
(selected by the current OS, see `ModCore.Abstractions.Platform`) so that the platform
assembly is visible to the AppDomain scan. The desktop and mobile platform modules and
their desktop/mobile-specific feature implementations live in those two assemblies.

Loading happens in two stages:

| Stage | Trigger | Typical modules |
|---|---|---|
| `Preload` | Inside `Core.Initialize` | `HashlinkVM`, `HashlinkHooks`, `NativeHooks`, `HlbootModule`, `HaxeProxyGeneratorModule`, `ModLoader`, `HlDeferredCallModule`, `HarmonyXModule` |
| `Normal` | Inside `IOnHashlinkVMReady` (`HaxeProxyGeneratorModule`) | `Game`, `GameBootModule`, `GameSaveModule`, `GameCDBModule`, `CDBManager`, `FsPak`, `MenuModule`, etc. |

> Why two stages? `Normal` modules usually depend on `dc.*` types from `GameProxy`, which
> only exist after the proxy assembly is loaded and `HaxeProxyManager.Initialize` completes.

## 3. Priorities

`Priority` determines **event dispatch order** (see `EventReceiverList`), and by convention
**lower runs earlier**. `ModulePriorities` (`Modules/ModulePriorities.cs`) centralizes the
core module slots:

| Constant | Value | Module |
|---|---|---|
| `Storage` | -1200 | storage-related |
| `NativeHook` | -1100 | `NativeHooks` |
| `HashlinkVM` | -1000 | `HashlinkVM` |
| `PlatformUtils` | -990 | platform utilities |
| `HashlinkHook` | -980 | `HashlinkHooks` |
| `Game` | -100 | `Game` |
| `NativeModuleResolver` | -100 | `NativeModuleResolverModule` |
| `ModLoader` | -50 | `ModLoader` |
| `Hlboot` | 10000 | `HlbootModule` (default `IOnFindingHlboot` handler) |

Note `HarmonyXModule` returns `-999999` directly, ensuring its Harmony patcher resolver is
registered as early as possible.

**When adding a module**: add a constant to `ModulePriorities` and return it from the
module. Do not use magic numbers.

## 4. Writing a Core Module

```csharp
[CoreModule(CoreModuleKind.Preload)]              // or Normal / Important
internal class MyModule : CoreModule<MyModule>, IOnGameInit
{
    public override int Priority => ModulePriorities.Game;   // reuse a slot or add a constant

    void IOnGameInit.OnGameInit()
    {
        Logger.Information("Game initialized");
    }
}
```

Access via `MyModule.Instance`.

Guidelines:

- Use a **primary constructor / parameterless constructor**; do not do heavy work in it.
  Put initialization in lifecycle events.
- Implement the interface **explicitly** (`void IOnGameInit.OnGameInit()`), not as a
  `public` method.
- Log with `Logger.Information("... {x}", x)`; never string interpolation.

## 5. Writing a Mod

```csharp
public class MyMod(ModInfo info) : ModBase(info), IOnGameInit
{
    public override void Initialize() { /* called after the VM is ready */ }

    void IOnGameInit.OnGameInit() { /* called after the window is created */ }
}
```

`ModBase` is also a `Module`, so it auto-registers as an event receiver. Differences:

- It is constructed by `DefaultModLoader` via `Activator.CreateInstance` at
  `IOnGameProxyLoaded` (so mod types can reference `GameProxy`).
- `Initialize()` is called by `DefaultModLoader` at `IOnBeforeGameInit`.
- Mod directories, `modinfo.json`, and dependency resolution are covered in
  [09-mod-loading-and-storage.md](09-mod-loading-and-storage.md).

## 6. Lifecycle and Registration Timing

| Moment | What happens | What it means for module authors |
|---|---|---|
| `LoadCoreModules(Preload)` | Preload modules construct and register receivers | Construction = registration; do not depend on GameProxy here |
| `IOnCoreModuleInitializing` | All Preload modules ready | Good for early native setup |
| `IOnCodeLoading` | Bytecode is read | Early bytecode access; GameProxy is generated during this stage |
| `IOnGameProxyLoaded` | GameProxy loaded; Mod instances constructed | Mods can reference `dc.*` types |
| `IOnModifyingHlCode` | Bytecode is patchable | Mixins take effect here |
| `IOnHashlinkVMReady` | VM ready; `Normal` modules construct | `HaxeProxyManager` is available |
| `IOnAdvancedModuleInitializing` | All Normal modules ready | Recommended time to install hooks/menus/patches |
| `IOnBeforeGameInit` | Before the Haxe entry; `Mod.Initialize()` | Mod initialization |
| `IOnGameInit` | Window created | Use when UI/window is needed |
| `IOnGameEndInit` | Initialization complete | |
| `IOnFrameUpdate` | Every frame | Watch performance |
| `IOnSaveConfig` / `IOnGameExit` | On exit | Persist state |

## 7. `noModsMode` and Debug Switches

- `--no-mods` or `DCCM_START_WITH_NO_MODS=true` sets `ContextConfig.noModsMode`. Only
  `Important` core modules load; all `ModBase`s are skipped.
- `DCCM_DISABLE_CORE_MODULES` disables specific core modules (full or short name,
  `;`-separated), useful for binary-search debugging.
- `DCCM_FORCE_PLATFORM` forces the current platform and therefore which
  `SupportOS`-filtered core modules load, as well as `GameInfo.IsMobile` and
  `GameInfo.IsDesktop`. Accepted values are `Windows`, `Linux`, `Android`, and
  `Desktop` (case-insensitive). For example, `DCCM_FORCE_PLATFORM=Android` on a
  desktop host selects `ModCore.Mobile` and loads `HlbootMobileModule` instead of
  `HlbootDesktopModule`; `ModCore.Mobile.dll` must be next to the host assembly
  (the build copies it there).

## 7.1 Platform Abstraction

Desktop/mobile differences are exposed as feature interfaces in the
`ModCore.Abstractions` namespace (`IPlatformUtils`, `ISplashUtils`, `IPakUtils`,
`ITextUtils`, `IFileUtils`, `IOptionsWidgetUtils`). The shared core never checks
`GameInfo.IsMobile`; it reads `ModCore.Abstractions.Platform`, which holds the
implementation of each feature. The platform core module in `ModCore.Desktop` or
`ModCore.Mobile` (`DesktopPlatformModule` / `MobilePlatformModule`) calls
`Platform.Register<T>()` for each implementation class; `Platform.Get<T>()` creates
the instance on first use, and the `Platform.*` properties are shortcuts for
`Get<T>()`. The implementations live in the matching platform project under the
`ModCore.Desktop.Utils` or `ModCore.Mobile.Utils` namespace and use that project's
own `GameProxy` reference. The platform modules live in the `ModCore.Desktop.Modules`
or `ModCore.Mobile.Modules` namespace, separate from the utility implementations.

The platform module registers the implementations whose types only use non-`dc`
types (`IPlatformUtils`, `ISplashUtils`) during the Preload stage. The remaining
implementations are registered when `IOnGameProxyLoaded` is raised, because their
types use `dc.*` types that do not exist until `GameProxy` is loaded. The platform
module uses `ModulePriorities.PlatformUtils` so this registration runs before mods
are constructed.
- `DCCM_CUSTOM_STARTUP_TYPE` / `DCCM_CUSTOM_STARTUP_METHOD` allow a completely custom entry
  point (see `DCCMShell/Shell.cs`).

## 8. Common Mistakes

| Symptom | Cause | Fix |
|---|---|---|
| `No instance of module 'X' was found.` | Module not loaded (disabled / OS mismatch / wrong stage) | Check `[CoreModule]` and loading stage |
| `Module 'X' has already been initialized.` | Module constructed twice | Do not `new` core modules manually; use `Instance` |
| `dc.*` type missing during mod init | Constructed before `IOnGameProxyLoaded` | Mod types should only be constructed after the proxy is loaded |
| Wrong event order | `Priority` reversed | Remember: lower runs earlier |

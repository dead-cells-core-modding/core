# 10 · Lifecycle & Event Reference

A consolidated reference for DCCM's lifecycle timeline and every framework event: signature,
attributes, trigger location, and intended use. Use this when implementing or debugging a
module.

Legend:

- **Once** — `[Event(true)]` (`Once | ShowInLog`); broadcast exactly once.
- **internal** — the interface is not public (framework-internal extension point).
- **Result** — returns `EventResult<T>`; the first receiver with `HasValue` short-circuits.

---

## 1. Lifecycle Timeline

```
Host start
  DeadCellsModding.exe → DCCMShell.Shell.StartFromShell
      → Startup.StartGame
          → Core.Initialize
              LoadCoreModules(Preload)
              IOnCoreModuleInitializing          (Once)
          → Broadcast IOnFindingHlboot
              HlbootModule (default finder)
          → Native.InitializeGame
              hl_code_read
                  IOnCodeLoading(ref bytes)       (Once)
                      GameProxy generate/load
                      IOnGameProxyLoaded          (internal)        ← construct Mod instances
                      IOnModifyingHlCode                          ← mixins patch bytecode
              hl_module_init
              IOnNativeVMReady
                  IOnHashlinkVMReady              (Once)
                      HaxeProxyManager.Initialize
                      LoadCoreModules(Normal)
                      IOnAdvancedModuleInitializing (Once, internal)
              IOnStartGame
                  GameStartup → run Haxe entry closure
          → _Boot.main
              IOnBeforeGameInit                   (Once)  ← Mod.Initialize()
          → Boot.init (window created)
              IOnGameInit                         (Once)
          → Boot.endInit
              IOnGameEndInit                      (Once)
          → every Boot.update(dt)
              IOnFrameUpdate(dt)
              IOnHeroUpdate(dt)  (if hero exists)
          → Hero.init / Hero.dispose
              IOnHeroInit / IOnHeroDispose
          → hl_sys_exit
              IOnSaveConfig
              IOnGameExit                         (Once)
```

## 2. Framework & VM Events

| Event | Signature | Attr | Triggered by | Purpose |
|---|---|---|---|---|
| `IOnCoreModuleInitializing` | `void OnCoreModuleInitializing()` | Once, internal | `Core.Initialize` | All `Preload` modules ready |
| `IOnAdvancedModuleInitializing` | `void OnAdvancedModuleInitializing()` | Once, internal | `HaxeProxyGeneratorModule` | All `Normal` modules ready; install hooks/patches |
| `IOnCodeLoading` | `void OnCodeLoading(ref ReadOnlySpan<byte> data)` | Once | `Native.Hook_hl_code_read` | Inspect/replace bytecode before VM load |
| `IOnFindingHlboot` | `EventResult<ReadOnlyMemory<byte>> OnFindingHlboot()` | — | `Startup` | Provide the hlboot bytecode before VM load |
| `IOnGameProxyLoaded` | `void OnGameProxyLoaded()` | —, internal | `HaxeProxyGeneratorModule` | Proxy loaded; construct mods (broadcast once in practice) |
| `IOnModifyingHlCode` | `void OnModifyingHlCode(HlCode code)` | — | `HaxeProxyGeneratorModule` | Apply bytecode mixins/edits |
| `IOnInjectingGameProxyMetadata` | `void OnInjectingGameProxyMetadata(Data)` | —, internal | `HaxeProxyGeneratorModule` | Inject cache metadata before validity check |
| `IOnConfiguringGameProxyCompiler` | `void OnConfiguringGameProxyCompiler(Data)` | —, internal | `HaxeProxyGeneratorModule` | Adjust `CompileConfig` before generation |
| `IOnNativeVMReady` | `void OnNativeVMReady(nint context)` | Once | `Native.InitializeGame` | VM initialized; `context` is `VMContext*` |
| `IOnHashlinkVMReady` | `void OnHashlinkVMReady()` | Once | `HashlinkVM` (from `IOnNativeVMReady`) | VM ready; `HaxeProxyManager` available |
| `IOnStartGame` | `void OnStartGame(nint context)` | Once | `Startup` | Run the Haxe entry closure |
| `IOnResolveNativeLib` | `EventResult<nint> OnResolveNativeLib(string name)` | — | native `Hook_resolve_library` | Resolve a native library |
| `IOnResolveNativeFunction` | `EventResult<nint> OnResolveNativeFunction(NativeFunctionInfo)` | — | native `Hook_hl_module_init_natives` | Resolve a native function |
| `IOnSaveConfig` | `void OnSaveConfig()` | — | `ProcessExit` / `hl_sys_exit` | Persist configuration |
| `IOnAfterLoadingAssets` | `void OnAfterLoadingAssets()` | — | `FsPak` | Load custom paks |

### Native GC Events

| Event | Signature | Trigger | Purpose |
|---|---|---|---|
| `IOnBeforeGC` | `void OnBeforeGC()` | before `hl_gc_major` | Observe a major GC start |
| `IOnAfterGC` | `void OnAfterGC()` | after `hl_gc_major` | Observe a major GC end |
| `IOnBeforeGCMark` | `void OnBeforeGCMark()` | before `gc_mark` | Update thread stack information |
| `IOnAfterGCMark` | `void OnAfterGCMark()` | after `gc_mark` | Observe the end of marking |
| `IOnGCSearchRoot` | `void OnGCSearchRoot(ref GCRoots roots)` | during managed root scanning | Supply managed roots to the GC |

## 3. Game Lifecycle Events

| Event | Signature | Attr | Trigger | Purpose |
|---|---|---|---|---|
| `IOnBeforeGameInit` | `void OnBeforeGameInit()` | Once | `_Boot.main` | Before Haxe entry; `Mod.Initialize()` |
| `IOnGameInit` | `void OnGameInit()` | Once | `Boot.init` | Window created |
| `IOnGameEndInit` | `void OnGameEndInit()` | Once | `Boot.endInit` | Initialization complete |
| `IOnFrameUpdate` | `void OnFrameUpdate(double dt)` | — | `Boot.update` | Per-frame update |
| `IOnGameExit` | `void OnGameExit()` | Once | `hl_sys_exit` | Shutdown |

## 4. Hero Events

| Event | Signature | Attr | Trigger |
|---|---|---|---|
| `IOnHeroInit` | `void OnHeroInit()` | — | `Hook_Hero.init` |
| `IOnHeroUpdate` | `void OnHeroUpdate(double dt)` | — | `Game.OnFrameUpdate` while hero exists |
| `IOnHeroDispose` | `void OnHeroDispose()` | — | `Hook_Hero.dispose` |

## 5. Save Events

| Event | Signature | Attr | Trigger |
|---|---|---|---|
| `IOnBeforeLoadingSave` | `void OnBeforeLoadingSave()` | — | `GameSaveModule` |
| `IOnAfterLoadingSave` | `void OnAfterLoadingSave(User data)` | — | `GameSaveModule` |
| `IOnBeforeSavingSave` | `void OnBeforeSavingSave(EventData)` | — | `GameSaveModule` |
| `IOnAfterSavingSave` | `void OnAfterSavingSave()` | — | `GameSaveModule` |
| `IOnBeforeSavingModdedSave` | `void OnBeforeSavingModdedSave(Action<string, JObject> setData)` | —, internal | `SaveManager` |
| `IOnAfterLoadingModdedSave` | `void OnAfterLoadingModdedSave(Func<string, JObject?> getData)` | —, internal | `SaveManager` |
| `IOnCopySave` | `void OnCopySave(EventData)` | — | `GameSaveModule` |
| `IOnDeleteSave` | `void OnDeleteSave(int? slot)` | — | `GameSaveModule` |

`IOnBeforeSavingSave.EventData` = `(User Data, bool OnlyGameData)`.
`IOnCopySave.EventData` = `(int SlotFrom, int SlotTo)`.

## 6. CDB / Pak / Language / Menu Events

| Event | Signature | Attr | Trigger |
|---|---|---|---|
| `IOnAfterLoadingCDB` | `void OnAfterLoadingCDB(_Data_ cdb)` | — | `GameCDBModule` |
| `IOnLoadedPak` | `void OnLoadedPak(string path)` | — | `FsPak` |
| `IOnUpdatedPakRecord` | `void OnUpdatedPakRecord(string path)` | — | `FsPak` |
| `IOnLoadingLanguage` | `void OnLoadingLanguage(string lang)` | — | `GetText` |
| `IOnAfterPauseMenuBuild` | `void OnAfterPauseMenuBuild(Pause pause)` | — | `MenuModule` |

## 7. Mod Discovery Events

| Event | Signature | Attr | Trigger |
|---|---|---|---|
| `IOnRegisterModsType` | `void OnRegisterModsType(AddModType add)` | Once | `ModLoader` |
| `IOnFindingMods` | `void OnFindingMods(Action<string> findMod)` | Once | `ModLoader` |
| `IOnCollectedModInfo` | `void OnCollectedModInfo(ModInfo info)` | — | `ModLoader` |
| `IOnPostprocessModInfos` | `void OnPostprocessModInfos(Dictionary<string, ModInfo>)` | Once | `ModLoader` |

`AddModType` = `delegate void AddModType(string typeName, Type infoType)`.

## 8. Hashlink / HaxeProxy / Native Extension Events

These are largely framework-internal but are worth knowing when extending the bridge.

| Event | Signature | Attr | Where | Purpose |
|---|---|---|---|---|
| `IOnAddHashlinkHook` | `void OnAddHashlinkHook(Data)` | —, internal | `HaxeProxy` | A typed `Hook_*` event subscribed |
| `IOnRemoveHashlinkHook` | `void OnRemoveHashlinkHook(Data)` | —, internal | `HaxeProxy` | A typed hook unsubscribed |
| `IOnHashlinkCreateEmptyInstance` | `EventResult<object> OnHashlinkCreateEmptyInstance(HashlinkType)` | —, internal | `HaxeProxy` | Create empty proxy instance |
| `IOnRegisterCustomType` | `void OnRegisterCustomType(Data)` | —, internal | `HaxeProxy` | Register custom C#-defined Haxe type |
| `IOnRegisterHashlinkThread` | `void OnRegisterHashlinkThread()` | — | `HashlinkSharp` | Thread registered with HL |
| `IOnResolveHashlinkType` | `EventResult<HashlinkType> OnResolveHashlinkType(Type)` | —, internal | `HashlinkSharp` | Resolve CLR type → HL type |
| `IOnActivateDotnetCompiledCode` | `void OnActivateDotnetCompiledCode(Data)` | —, internal | `HashlinkSharp` | Set up original pointer for compiled code |
| `IOnHashlinkDynGet` | `EventResult<object?> OnHashlinkDynGet(Data)` | —, internal | `ModCore.Native` | Intercept dynamic field get |
| `IOnHashlinkDynSet` | `EventResult<bool> OnHashlinkDynSet(Data)` | —, internal | `ModCore.Native` | Intercept dynamic field set |
| `IOnHashlinkDynHasField` | `EventResult<bool> OnHashlinkDynHasField(Data)` | —, internal | `ModCore.Native` | Intercept field existence check |
| `IOnPrepareExceptionReturn` | `EventResult<nint> OnPrepareExceptionReturn(nint)` | —, internal | `ModCore.Native` | Prepare exception return frame |

## 9. Receiver Templates

### Event-only receiver

```csharp
internal class MyListener : IEventReceiver, IOnFrameUpdate
{
    public MyListener() => EventSystem.AddReceiver(this);

    public int Priority => 0;

    void IOnFrameUpdate.OnFrameUpdate(double dt) { /* ... */ }
}
```

### Core module

```csharp
[CoreModule(CoreModuleKind.Preload)]
internal class MyModule : CoreModule<MyModule>, IOnGameInit, IOnGameExit
{
    public override int Priority => ModulePriorities.Game;
    void IOnGameInit.OnGameInit() { /* ... */ }
    void IOnGameExit.OnGameExit() { /* ... */ }
}
```

### Mod

```csharp
public class MyMod(ModInfo info) : ModBase(info), IOnBeforeGameInit, IOnFrameUpdate
{
    public override void Initialize() { /* VM ready, proxy available */ }
    void IOnBeforeGameInit.OnBeforeGameInit() { /* mod setup */ }
    void IOnFrameUpdate.OnFrameUpdate(double dt) { /* per-frame */ }
}
```

### Result-producing receiver

```csharp
internal class MyResolver : IEventReceiver, IOnResolveNativeFunction
{
    public MyResolver() => EventSystem.AddReceiver(this);

    public int Priority => 0;

    EventResult<nint> IOnResolveNativeFunction.OnResolveNativeFunction(
        IOnResolveNativeFunction.NativeFunctionInfo info)
    {
        if (info.libname == "std" && info.name == "my_fn")
            return myFunctionPointer;      // implicit EventResult<nint>
        return default;                    // no value: continue to next receiver
    }
}
```

## 10. Priority Guidance

| Need | Suggested `Priority` |
|---|---|
| Must run before everything (install patchers) | large negative (e.g. `-999999`) |
| Early native/VM setup | use `ModulePriorities.*` negative constants |
| Ordinary mods | `0` (default) |
| Must run after other mods | positive values |
| Cleanup on exit | positive values |

Remember: receivers are invoked in **ascending** priority (lower first). To run last, return a
larger number.

## 11. Quick Debug Checklist

| Symptom | Check |
|---|---|
| Receiver never called | Registered? Correct interface? Event actually broadcast? `Once` already consumed? |
| Wrong order | `Priority` sign/relative order |
| `dc.*` type missing | Ran before `IOnGameProxyLoaded` / `HaxeProxyManager.Initialize` |
| Patching has no effect | Did `IOnModifyingHlCode` actually have receivers? Context loaded after? |
| Hook never triggers | VM ready? Correct type/proto name? `Enable()` called? |
| Crash on background thread | Thread registered? Posted via `Game.SynchronizationContext`? |
| Save data missing | Handling modded-save events? Correct save slot? |

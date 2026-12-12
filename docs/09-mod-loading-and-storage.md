# 09 · Mod Loading and Storage

This document covers how mods are discovered and loaded, how configuration and save data are
persisted, and how framework resources (pak/CDB) fit in. It is useful both for core developers
maintaining the loader and for anyone extending the storage layer.

Source: `ModCore/Modules/Internals/Mods/`, `ModCore/Mods/`, `ModCore/Storage/`,
`ModCore/Modules/Internals/HxbitModule.cs`, `ModCore/Modules/SaveManager.cs`.

---

## 1. Discovery and Loading Flow

`ModLoader` (`[CoreModule(Preload)]`, `Priority = ModLoader`) drives discovery in
`IOnCoreModuleInitializing`:

```
1. Collect registered mod types
   Broadcast IOnRegisterModsType -> map "type" string -> ModInfo subclass
   (DefaultModLoader registers "mod", "library", "default"; SideResModLoader registers "res")

2. Collect candidate directories
   - coremod/mods/* (FolderInfo.Mods)
   - DCCM_EXTRA_MODS_PATHS env / last cached extra paths
   - IOnFindingMods callbacks (mods may add paths)

3. For each directory with modinfo.json
   - parse JSON, read "name" (deduplicate), log version
   - resolve the "type" to a ModInfo subclass and deserialize
   - warn on DCCM version mismatch
   - set ModRoot (mod dir) and ModDataRoot ({CORE_DATA}/<name>)
   - add to modInfos

4. Broadcast IOnPostprocessModInfos(modInfos)

5. For each mod: check dependencies (warn if missing), broadcast IOnCollectedModInfo(info)
```

Then `DefaultModLoader` (also `Preload`) reacts to `IOnCollectedModInfo`:

- loads each assembly from the mod root (`Assembly.LoadFrom`);
- at `IOnGameProxyLoaded`, constructs the `MainModType` (must derive from `ModBase`) via
  `Activator.CreateInstance(type, dinfo)`;
- at `IOnBeforeGameInit`, calls `mod.Initialize()`.

> This is why a mod's constructor may safely reference `dc.*` types: construction happens after
> `GameProxy` is loaded.

## 2. `modinfo.json`

`ModInfo` fields (`ModCore/Mods/ModInfo.cs`):

| JSON key | Property | Notes |
|---|---|---|
| `name` | `Name` | required, unique |
| `version` | `Version` | required, string |
| `type` | `Type` | required; selects the `ModInfo` subclass |
| `dependencies` | `Dependencies` | list of mod names |
| `repositoryUrl` | `RepositoryUrl` | optional |
| `license` | `License` | optional |
| `dccmversion` | `DCCMVersion` | optional target DCCM version |

`DefaultModInfo` adds:

| JSON key | Property | Notes |
|---|---|---|
| `main` | `MainModType` | full type name of the entry class; empty = library |
| `assemblies` | `Assemblies` | assembly file names under the mod root |
| `pseudocode` | `PseudocodeFunctions` | functions to generate pseudocode for (`ns.class.method` or `#index`) |

`SideResModInfo` (`type: "res"`) adds `Paks` — pak files to load.

> The MDK normally **generates/merges** `modinfo.json` during build (`GenerateModInfo`), so
> hand-writing it is optional for mod authors.

### Mod types

| Type | Info class | Behavior |
|---|---|---|
| `mod` / `default` | `DefaultModInfo` | Loads assemblies and a `ModBase` entry |
| `library` | `DefaultModInfo` | Assemblies loaded, but no entry point (`main` empty) |
| `res` | `SideResModInfo` | Registers `res.pak` files for loading; no code |

## 3. Version and Dependency Checks

- **DCCM version**: if `modinfo.json` declares `dccmversion`, `ModLoader` parses it and warns
  when it is newer than, or has a different major than, `GameInfo.DCCMVersion`.
- **Dependencies**: every name in `Dependencies` must exist in `modInfos`; missing ones log a
  warning. There is currently **no topological load order guarantee** based on dependencies —
  mods that require ordering should coordinate via events.
- **Game version**: `GameBootModule` warns if `GameInfo.GameVersion != GameInfo.DCCMVersion.Major`.

## 4. Folder Layout (`FolderInfo`)

`FolderInfo` (`ModCore.Common/Storage/FolderInfo.cs`) is the single source of truth for paths:

| Property | Token | Default |
|---|---|---|
| `CoreRoot` | `CORE_ROOT` | directory three levels above `FolderInfo`'s assembly |
| `NativeRoot` | `CORE_NATIVE_ROOT` | `{CORE_ROOT}core/native` |
| `CurrentNativeRoot` | `CORE_CURRENT_NATIVE_ROOT` | `{CORE_NATIVE_ROOT}<win|linux>-x64` |
| `GameRoot` | `GAME_ROOT` | `{CORE_ROOT}../` |
| `SaveRoot` | `SAVE_ROOT` | `{GAME_ROOT}/save` |
| `Logs` | `CORE_LOGS` | `{CORE_ROOT}/logs` |
| `Config` | `CORE_CONFIG` | `{CORE_ROOT}/config` |
| `Cache` | `CORE_CACHE` | `{CORE_ROOT}/cache` |
| `Data` | `CORE_DATA` | `{CORE_ROOT}/data` |
| `Mods` | `CORE_MODS` | `{CORE_ROOT}/mods` |

Use `folder.GetFilePath(name)` / `GetFolderPath(name)` rather than `Path.Combine` with
hard-coded strings. `FolderInfo.OnRebuildInfo` fires when a path is recomputed.

## 5. Configuration (`Config<T>`)

`Config<T>` (`ModCore/Storage/Config.cs`) stores JSON under `FolderInfo.Config`:

```csharp
public class MyConfig
{
    public bool Enabled { get; set; } = true;
    public int Value { get; set; } = 42;
}

var config = new Config<MyConfig>("my_config_key");
config.Value.Enabled = false;
config.Save();                       // or wait for IOnSaveConfig
```

Behavior:

- `Value` lazily loads from `<ConfigName>.json`; if the file is missing or invalid, a new
  instance is created and immediately saved.
- `Config<T>` implements `IOnSaveConfig`, so it auto-saves on `ProcessExit` / `hl_sys_exit`
  (the framework broadcasts `IOnSaveConfig`).
- `SerializerOptions` can be customized (defaults to indented JSON).
- The framework's own config is `Core.Config` (type `CoreConfig`, file `modcore.json`).

`CoreConfig` fields include `GeneratePseudocodeAssembly`, `AllowCloseConsole`,
`UseGameCDBManager`, `AllowLockCursor`, `EnableGoldberg`, `AutoRefreshFxAtlas`,
`SkipLogoSplash`, `EnableMesaD3D12`, `UseOldSFX`, etc.

## 6. Modded Save Data (`SaveData<T>`)

DCCM stores mod save data **alongside** the game save in a `.modded.json` file.

`SaveManager` (`[CoreModule(Normal)]`):

- Computes the modded path with `GetModdedSavePath(slot)` (change extension to
  `.modded.json`).
- `IOnAfterLoadingSave`: reads the JSON, keeps `currentSave`, then broadcasts
  `IOnAfterLoadingModdedSave` with a `getData(name)` callback.
- `IOnAfterSavingSave`: broadcasts `IOnBeforeSavingModdedSave` with a `setData(name, obj)`
  callback, then writes the merged JSON.
- `IOnCopySave` / `IOnDeleteSave`: keep the modded file in sync with the game save slot.

`SaveData<T>` (`ModCore/Storage/SaveData.cs`) is the convenient wrapper:

```csharp
var save = new SaveData<MyData>("unique_key");
save.Value.SomeField = 1;

class MyData { public int SomeField { get; set; } }
```

It implements `IOnBeforeSavingModdedSave` / `IOnAfterLoadingModdedSave` and uses
`JObject.FromObject` / `ToObject<T>`.

> `SaveData<T>` uses JSON (Newtonsoft), not the game's binary format. It is per-slot and
> separate from the game save, so mod data survives independently.

## 7. Hxbit Serialization (Game Save Format)

The game's save format is **Hxbit** (a binary serializer). DCCM can participate in it via
`HxbitModule` (`[CoreModule(Normal)]`), which lets mod data ride inside the game's own save
stream when needed.

Key pieces:

- `IHxbitSerializable<TData>` with `GetData()` / `SetData(TData)` — implement to be (de)serialized
  by Hxbit.
- `ModCore/Serialization/SerializeContext.cs` / `DeserializeContext.cs` — per-serializer state,
  object queues, and dependency tracking.
- `HxbitModule` hooks the generated `Serializer` methods (`beginSave`, `endSave`, `addObjRef`,
  `beginLoad`, `endLoad`) and writes an **extra-data trailer** identified by
  `MAGIC_NUMBER_EXTRA_DATA` (`0x004443434D435300`) and a `CURRENT_VERSION`.
- It also hooks `$Type.resolveClass` so custom C#-defined Haxe types can be resolved during
  deserialization.

This is more invasive than `SaveData<T>`; prefer JSON `SaveData<T>` unless you must interleave
with the game's own object graph.

## 8. Resources: Pak and CDB

- `FsPak` (`[CoreModule(Normal)]`) wraps the game's pak `FileSystem` and raises
  `IOnLoadedPak`, `IOnUpdatedPakRecord`, and `IOnAfterLoadingAssets`. Load custom `res.pak`
  files in `IOnAfterLoadingAssets`.
- `CDBManager` handles CDB (game data) loading; `GameCDBModule` hooks `$Data.loadJson` and
  broadcasts `IOnAfterLoadingCDB`. Mods can alter CDB via their generated diff CDB (MDK).
- `SideResModLoader` registers `res.pak` files from `res`-type mods and reloads altered CDB in
  `_Boot.initRes`.

## 9. Cache Files (`CacheFile`)

`CacheFile` (`ModCore.Common/Storage/CacheFile.cs`) is a hash-validated cache used for
`hlboot.dat` and `GameProxy.dll`:

- `<name>` is the cached file; `<name>.cache` is JSON metadata containing the file's SHA384 and
  arbitrary named metadata blobs.
- `UpdateMetadata(name, value)`: if the value changed, the cache is marked invalid.
- `UpdateCache(data)` / `UpdateCache()`: write content and update the file hash, marking valid.
- `TryGetCache(out span)`: returns the bytes only if valid.
- `DCCM_DEBUG_OPTION_CACHE_INVALID=true` forces a cache miss for debugging.

`HaxeProxyGeneratorModule` uses two caches:

```csharp
public readonly CacheFile hlbootCache = new("hlboot.dat");
public readonly CacheFile proxyCache  = new("GameProxy.dll");
// metadata: "code" (SHA384 of bytecode), "version", "generate_p", "pseudocode_list"
```

## 10. Rules and Pitfalls

1. **Construct mods only after `IOnGameProxyLoaded`.** Referencing `dc.*` earlier fails.
2. **Do not block in `Initialize`.** The game is waiting on `IOnBeforeGameInit`.
3. **Use `FolderInfo`.** Hard-coded paths break non-standard installs.
4. **`CacheFile` metadata must be deterministic.** Non-deterministic metadata (timestamps,
   random ids) causes perpetual cache invalidation.
5. **Version checks are warnings, not hard failures.** If your mod requires a stricter check,
   enforce it in `Initialize`.
6. **Dependency order is not guaranteed.** Use events/priority, not load order.
7. **`SaveData<T>` is JSON and per-slot; `Hxbit` is the game's binary format.** Choose based on
   whether you need to interleave with game objects.
8. **Do not write outside `ModDataRoot` / `FolderInfo.Data`.** Respect the storage contract.

# AGENTS.md — Dead Cells Core Modding

> Instructions for AI coding agents working on this project.

## Project Identity

**DeadCellsCoreModding** is a modding framework for *Dead Cells* (Motion Twin / Evil Empire). It intercepts the game's Hashlink VM (the Haxe-based runtime Dead Cells runs on) and injects managed .NET code, allowing mods written in C# to interact with and modify the game at runtime.

| Property | Value |
|---|---|
| **Version** | `35.17.1` (in `Directory.Build.props`) |
| **License** | MIT |
| **Target Framework** | .NET 11 (`net11.0`, `runtime-async=on`) |
| **Platforms** | Windows x64, Linux x64, Android arm64 |
| **Game Stores** | Steam, GOG |
| **Repo** | `github.com/dead-cells-core-modding/core` |
| **Docs** | https://dead-cells-core-modding.github.io/docs/docs |
| **Developer Docs** | `docs/` — architecture, module/event system, interop, hooks, patching, lifecycle (start at `docs/README.md`) |

---

## Architecture Overview

### Boot Flow

```
deadcells.exe / DeadCellsModding.exe (launcher shell)
  → SteamStartShell / GOGStartShell (Windows) or DeadCellsModding
    → nethost locates .NET runtime
    → loads DCCMShell.dll (sources/DCCMShell/Shell.cs)
      → Startup.StartGame() (sources/ModCore/Startup.cs)
        → Checks .NET 11+ runtime
        → Serilog initialization (LogInitializer)
        → Prints startup banner (version, repository, license)
        → Core.Initialize() (sources/ModCore/Core.cs)
          → Assembly resolve hooks
          → Loads [CoreModule(CoreModuleKind.Preload)] modules
          → Broadcasts IOnCoreModuleInitializing
        → Loads hlboot.dat bytecode (from hlboots/desktop/, or embedded in deadcells_gl.exe)
        → Native.InitializeGame() → starts Hashlink VM
          → hl_code_read: generates/caches GameProxy.dll via HashlinkNET.Compiler,
            broadcasts IOnGameProxyLoaded, then lets receivers modify bytecode
            through IOnModifyingHlCode (bytecode Mixins apply here)
          → VM ready: initializes HaxeProxy binding, then loads Normal core modules
        → Broadcasts lifecycle events (IOnGameInit, IOnFrameUpdate, etc.)
```

On Steam, `SteamStartShell` (published as `deadcells.exe`) wraps `SteamLauncher`, which performs
Workshop sync/self-update and then launches `DeadCellsModding`.

### Two-Layer Module System

1. **Core Modules** (`CoreModule<T>`) — Built-in framework services. Annotated with `[CoreModule(CoreModuleKind.Preload | Normal | Important)]`. Filtered by OS support (`SupportOSKind`). Singletons via `Module<T>.Instance`. Ordered by priority constants in `ModulePriorities.cs`.

2. **User Mods** (`ModBase`) — Third-party mods loaded from `coremod/mods/` by `ModLoader` (`Modules/Internals/Mods/`). Discovered via `modinfo.json` metadata. Implement lifecycle event interfaces.

### Event System (Interface-Based Pub/Sub)

Modules implement event interfaces (e.g., `IOnGameInit`, `IOnFrameUpdate`, `IOnBeforeGameInit`). The `EventSystem` (in `ModCore.Common`) broadcasts by interface type and discovers all receivers. Registration is automatic in the `Module` constructor via `EventSystem.AddReceiver(this)`.

---

## Directory Map

### `sources/` — Main C# Solution (`DeadCellsCoreModding.slnx`)

| Project | Role |
|---|---|
| **ModCore** | Core modding framework — initialization, module system, event bus, mod loading, hooks, bytecode mixins, storage, menus, serialization |
| **ModCore.Common** | Shared utilities — `EventSystem`, collections, storage abstractions, native helpers (namespace `ModCore`) |
| **ModCore.Desktop** | Desktop platform implementations of the `ModCore.Abstractions` feature interfaces, plus desktop-only core modules (`HlbootDesktopModule`, `DesktopHudModule`) |
| **ModCore.Mobile** | Mobile platform implementations of the `ModCore.Abstractions` feature interfaces, plus mobile-only core modules (`HlbootMobileModule`) |
| **ModCore.Assets** | Asset bundling (requires MDK installed) |
| **ModCore.Native** | Native interop — P/Invoke, static bridge stubs (NASM-assembled x64, clang-assembled AArch64), memory mgmt, platform abstraction |
| **ModCore.Native.Fody** | Fody IL weaver — rewrites `HashlinkNative` P/Invoke stubs into runtime symbol resolution |
| **DCCMShell** | Bridge DLL called by the launcher; sets up env and invokes `Startup.StartGame()` |
| **DeadCellsModding** | NativeAOT launcher EXE — uses `nethost` to load .NET runtime and DCCMShell |
| **SteamLauncher** | Steam Workshop sync, self-update, and game launch logic used by `SteamStartShell` |
| **SteamStartShell** | Steam-specific launcher (published as `deadcells.exe`; workshop support, error reporting) |
| **GOGStartShell** | GOG-specific launcher |
| **HashlinkSharp** | Hashlink VM bridge — wraps native HL API in C# (threads, marshaling, reflection) |
| **HashlinkNET.Bytecode** | HL bytecode reader/writer/editor — parses `.hlb` into C# object model and re-serializes modifications |
| **HashlinkNET.Compiler** | HL bytecode → .NET proxy assembly compiler (emits `GameProxy`; optional pseudocode debug output) |
| **HaxeProxy** | Runtime proxy binding — wraps HL objects as strongly typed C# proxies; supports custom inheritance and proto overrides |
| **HaxeDocs** | Haxe documentation parser |
| **NonPublicNativeMembers** | Native member scanner — reads PDB/ELF for non-public function signatures |

### `sources/ModCore/` Internal Structure

| Directory | Purpose |
|---|---|
| `Events/Interfaces/` | Lifecycle event interfaces (`IOnGameInit`, `IOnFrameUpdate`, `IOnBeforeGameInit`, `IOnSaveConfig`, etc.) |
| `Events/Interfaces/Game/` | Game-specific events (CDB, Pak, Save, Hero, Menu) |
| `Events/Interfaces/Mods/` | Mod discovery/registration events |
| `Events/Interfaces/VM/` | Hashlink VM and native resolution events |
| `Modules/` | Core framework services (`Game`, `GameStartup`, `HashlinkHooks`, `HashlinkVM`, `CDBManager`, `SaveManager`, `StorageManager`, `MenuModule`, `FsPak`, `GetText`, `NativeHooks`) plus `CoreModule<T>`, `CoreModuleAttribute`, and `ModulePriorities` |
| `Modules/Internals/` | Internal modules (`HaxeProxyGeneratorModule`, `HxbitModule`, `HarmonyXModule`, `NativeModuleResolverModule`, `SFXModule`, `AtlasRefresherModule`, `HlDeferredCallModule`), with subfolders `Game/` (boot, CDB, save, splash, achievements, misc), `Mods/` (`ModLoader`, `DefaultModLoader`, `SideResModLoader`), and `Fix/` |
| `Modules/Platforms/` | Platform-specific core modules (`SteamPlatformModule`) |
| `Hooks/` | `HashlinkHookManager`, `HashlinkFunctionPatcher`, `HookOrigClosure` — dynamic IL adapters for game hooks |
| `Mixin/` | Bytecode Mixin API (`HlMixin`, `HlPatchAttribute`, `HlInjectAttribute`, `HlOverwriteAttribute`, `HlReturnAttribute`, `HlInjectionPoint`, deferred calls) |
| `Menu/` | `IModMenu` / `IModMenuProvider` interfaces |
| `Mods/` | `ModBase` (user mod base class), `ModInfo` (JSON metadata) |
| `Storage/` | `Config<T>` (JSON config), `SaveData<T>` (per-save data), `IHxbitSerializable` |
| `Serialization/` | Hxbit serialization (game save format) |
| `Utilities/` | String/Array/Bytes/Color/Enum/Process utilities |

### `sources/native/` — Native Runtime (C/C++, CMake)

| Subdirectory | Role |
|---|---|
| `modcorenative/` | Core native library (`modcorenative.dll/.so`) — links Hashlink with .NET nethost and hosts the native bridge |
| `3rd/hashlink/` | Vendored Hashlink VM source (MIT, git submodule) |
| `3rd/tinycc/` | Vendored TinyCC submodule (no longer built or used at runtime) |
| `tinycc/` | Old TinyCC build shim (not part of the native build) |
| `modcorenative/x64/` | x64 NASM bridge stubs (`stubs.asm`, shared by Linux ELF64 and Windows Win64) and `config.c` |
| `modcorenative/arm64/` | AArch64 bridge stubs (`stubs.S`, clang) and `stubs.c` |
| `hdlls/` | Custom Hashlink DLLs — Steamworks/GOG plugins (git submodule) |
| `host_lib/` | Host library for NativeAOT linking |

### `mdk/` — Mod Development Kit (separate solution `mdk.slnx`)

The MDK is the toolchain mod authors install. It includes MSBuild targets (`ModCore.Tasks`,
`build.props`/`build.targets`), proxy assemblies, and the `DCCMTool` CLI.

| Project | Role |
|---|---|
| **DCCMTool** | CLI used by build + mods — game proxy generation, CDB/pak tools, native member scanning, Workshop upload |
| **ModCore.Tasks** | MSBuild task assembly (`ResolveModDependencies`, modinfo generation) |
| **DeadCellsCoreModding.MDK** | MSBuild `.props`/`.targets` imported by mod projects |
| **MDK.Package** | Packs/installs the MDK (`install.ps1`, `install-linux.sh`) |
| **GameRes.Core** | CDB/pak/atlas resource types shared with tools |

`HaxeParser/` contains experimental Haxe test sources and is not part of `mdk.slnx`.

### `sample/` — Example Mods (separate solution `sample.slnx`)

| Project | Type | What it demonstrates |
|---|---|---|
| `SampleSimple` | mod | Minimal mod: lifecycle events, asset loading |
| `SampleWeapon` | mod | Hashlink hooking, custom weapon, CDB diff, hxbit serialization |
| `SampleHook` | mod | Hook patterns |
| `DoubleCells` | mod | Gameplay modification |
| `DebugMod` | mod | Debug utilities |
| `LibraryMod` | library | Shared library pattern |

### `test/` — Integration Tests & Benchmarks

- **TestRunner** — xUnit v3 test project on Microsoft.Testing.Platform (single-threaded, 600s timeout)
- **TestMod** — Minimal mod used during integration tests
- **Benchmark** — BenchmarkDotNet project for marshaling, hooks, proxies, and event dispatch
- Test files cover marshaling, GC, proxies, custom Haxe types, hooks, Mixin, mod loading, events, exceptions, and pseudocode hashes (see `test/TestRunner/`)

### `3rd/` — Vendored Third-Party Binaries

| Library | License | Purpose |
|---|---|---|
| Goldberg | LGPL 3.0 | Steam emulator for non-Steam environments |
| Steamworks.NET | MIT | Steamworks SDK .NET bindings |
| RectpackSharp | MIT | Rectangle packing |
| Mesa-d3d12 | MIT | D3D12 Mesa runtime for Windows |

### Other Directories

| Directory | Purpose |
|---|---|
| `hlboots/` | Precompiled game boot bytecode: `desktop/` (Steam/GOG) and `mobile/` (metadata-only, from `mobile_native/*.so`) |
| `docs/` | Core developer documentation — architecture, module/event system, interop, hooks, patching, lifecycle |
| `build/` | Cake Frosting build project (C# build automation) |
| `bin/` | Build output — native DLLs, managed assemblies, MDK, logs, mods |
| `workshop-publish/` | Steam Workshop publishing staging |
| `.opencode/` | OpenCode commands and configuration (`commands/commit.md`, `commands/release-info.md`) |

---

## Build System

### Cake Frosting (Primary Build Orchestrator)

Build logic is a [Cake Frosting](https://cakebuild.net/docs/frosting/) .NET console project in `build/` (`Build.csproj`, `Program.cs`, `BuildContext.cs`, `Tasks.cs`). Tasks are discovered via `[TaskName]` / `[IsDependentOn]` attributes. Bootstrapped via `build.cmd`/`build.ps1`/`build.sh`, which auto-download the .NET SDK if missing and run `dotnet run --project build/Build.csproj -- ...`.

Select targets with repeated `--target=<Name>` (for example `./build.ps1 --target=BuildMDK --target=BuildCore`) and the configuration with `--configuration Debug|Release`.

**Build Targets (in dependency order):**

| Target | What it does |
|---|---|
| `BuildNative` | CMake build of native runtime (modcorenative, hljit, libhl) + Goldberg copy + Mesa d3d12 copy + native member scanning via DCCMTool |
| `GenerateGameProxy` | Runs DCCMTool to generate and separately merge per-boot proxies: `hlboots/desktop/*.dat` → `mdk/bin/ref/desktop/GameProxy.dll`, `hlboots/mobile/*.dat` → `mdk/bin/ref/mobile/GameProxy.dll`, then merges the two into `mdk/bin/ref/all/GameProxy.dll` (common API for target platform `all`) |
| `GenerateMobileHlboot` | Converts `mobile_native/*.so` HL/C libraries into metadata hlboots under `hlboots/mobile/` via DCCMTool (`dehlc extract`) |
| `BuildCore` | Builds DCCMShell and the managed core assemblies |
| `BuildShell` | Publishes SteamStartShell/GOGStartShell (Windows) and DeadCellsModding; skipped for the Android target |
| `BuildMDK` | Builds `mdk/mdk.slnx` and publishes/copies to `bin/core/mdk/` |
| `BuildAssets` | Builds ModCore.Assets (requires MDK installed first) |
| `BuildAll` | Default target — BuildNative → BuildCore → BuildShell → BuildMDK → BuildAssets |
| `DownloadWin64Bin` / `DownloadLinux64Bin` | Fetch latest release archives into `workshop-publish/` |
| `GenerateReleaseInfo` | Uses OpenCode to generate release notes |
| `Release` | Commits release info, tags `v<version>`, and pushes |
| `PublishMAPI` | Uploads to Steam Workshop |
| `PublishDiscordAnnouncement` | Posts the release to Discord via webhook |

### Native Build (CMake + Ninja)

- **Presets**: `win-x64-{debug,release}`, `linux-x64-{debug,release}`
- **Compilers**: MSVC (Windows), GCC (Linux)
- **Prerequisites**: OpenAL and SDL3 headers/libs under `sources/native/3rd/hashlink/include/` (manual download steps in `README.md`)
- **C Standard**: C11, **C++ Standard**: C++17
- **Output**: `bin/core/native/{platform}-{arch}/`

### Key MSBuild Properties

From root `Directory.Build.props`:
```xml
<Version>35.17.1</Version>
<TargetFramework>net11.0</TargetFramework>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks>
<Platforms>AnyCPU;x64;arm64</Platforms>
<EmbedUntrackedSources>true</EmbedUntrackedSources>
<CETCompat>false</CETCompat>
<Features>runtime-async=on</Features>
```

`Nullable` and `ImplicitUsings` are enabled per-project (test and sample projects set them
explicitly) rather than globally in `Directory.Build.props`.

### Build Output Structure

```
bin/core/
├── host/startup/       — DeadCellsModding.exe (launcher) + steam/gog shells (deadcells.exe)
├── host/               — ModCore.dll, DCCMShell.dll, all managed assemblies
├── mdk/                — MDK toolchain (install.ps1, ref/, bin/, tools/)
└── native/{platform}/  — modcorenative.dll, libhl.dll, hljit.dll, hdlls, goldberg/, mesa-d3d12/
```

---

## Coding Conventions

### General

- Readability first. Prefer direct, linear code; do not stack branches, abstractions, or wrappers for theoretical edge cases. Keep the code easy for humans and AI to understand, locate, and modify.
- Do not omit braces for `if`, `while`, or `for`; always use `{}` even for a single-statement body.
- Use mature libraries instead of reinventing them, unless the dependency's size or complexity is clearly not worth it.
- Prefer modern .NET/C# features. When a thread gate is needed, use `System.Threading.Lock` instead of `object`.
- Do not add overloads only for compatibility. The project is in fast development and has no ABI stability guarantee for external consumers; extend the method with optional parameters and default values instead, and update every call site in the same change.

### `.editorconfig` Rules (`sources/.editorconfig`)

| Rule | Value |
|---|---|
| Indentation | 4 spaces, tabs = 4 |
| Line endings | LF |
| Encoding | UTF-8 |
| Trailing newline | Required |
| `var` usage | Preferred for built-in types, when type is apparent, and elsewhere |
| Namespaces | Block-scoped (`namespace X { ... }`) |
| `this.` qualification | Disabled |
| Expression-bodied | Properties/indexers/accessors = yes; methods/constructors = no |
| Pattern matching | Prefer `is` over `as`, switch expressions, `not` patterns |
| Primary constructors | Preferred (`class Foo(Bar bar) : Base(bar)`) |
| Nullable | Enabled project-wide |
| Naming | PascalCase types/methods/properties; `I` prefix for interfaces |
| Unsafe blocks | Allowed (required for native interop) |

### XML Documentation

- `GenerateDocumentationFile=true` in `ModCore.csproj`
- All public types and members require `<summary>` XML doc comments
- Use `<param>`, `<returns>`, `<exception>`, `<typeparam>`, `<see cref="..."/>`
- Use `<inheritdoc/>` for inherited docs
- `#pragma warning disable CS1591` allowed for internal-only files (e.g., `ModulePriorities.cs`)

### Namespace Convention

Namespace matches folder structure:
```
ModCore.Events.Interfaces.Game.Save  →  Events/Interfaces/Game/Save/
ModCore.Modules.Internals            →  Modules/Internals/
ModCore.Utilities                    →  Utilities/
```

### Primary Constructor Pattern

Strongly preferred. Module/mod constructors use the primary constructor syntax:
```csharp
public class SimpleMod(ModInfo info) : ModBase(info), IOnGameInit { ... }
```

### Logging (Serilog)

- Structured logging throughout — use `Logger.Information("message {var}", value)` not string interpolation
- Per-module logger via `Log.ForContext("SourceContext", typeof(TModule).Name)`
- Log levels: `Information`, `Warning`, `Error(ex, ...)`, `Fatal(ex, ...)`
- Output: `logs/log_latest.log` + timestamped archives (max 31 files)

### Error Handling

- Only handle problems that can actually occur in the current call chain and must be handled here. Do not re-validate conditions already guaranteed by the caller, the type system, or object lifetime.
- Do not swallow exceptions in empty `try/catch`; let them propagate.
- **Module boundaries**: `catch (Exception ex) { Logger.Error(ex, "message"); }` — log and continue
- **Top-level fatal**: `Logger.Fatal(ex, "Fatal Error")` then `Environment.Exit(-1)`
- **Hashlink boundary**: Use `ExceptionDispatchInfo` for re-throwing across the native/managed boundary
- Never silently swallow exceptions without at least logging

---

## Module & Event System (API Patterns)

### Creating a Core Module

```csharp
[CoreModule(CoreModuleKind.Preload)] // or .Normal
internal class MyModule : CoreModule<MyModule>, IOnGameInit
{
    public override int Priority => -500; // lower = earlier (see ModulePriorities.cs)

    void IOnGameInit.OnGameInit()
    {
        Logger.Information("Game initialized!");
    }
}

// Accessed anywhere via: MyModule.Instance
```

### Key Lifecycle Interfaces

| Interface | When Called |
|---|---|
| `IOnCoreModuleInitializing` | After preload modules load, before normal modules |
| `IOnAdvancedModuleInitializing` | During advanced module initialization |
| `IOnBeforeGameInit` | Before game Haxe entry point executes |
| `IOnGameInit` | When game window is created |
| `IOnGameEndInit` | When game fully initialized |
| `IOnFrameUpdate` | Every frame |
| `IOnGameExit` | When game exits |
| `IOnSaveConfig` | On config save |
| `IOnAfterLoadingAssets` | After game resources loaded |
| `IOnAfterLoadingCDB` / `IOnLoadedPak` / `IOnUpdatedPakRecord` / `IOnLoadingLanguage` | CDB and Pak loading |
| `IOnBeforeLoadingSave` / `IOnAfterLoadingSave` / `IOnBeforeSavingSave` / `IOnAfterSavingSave` | Save lifecycle |
| `IOnBeforeSavingModdedSave` / `IOnAfterLoadingModdedSave` | Modded save data |
| `IOnHashlinkVMReady` / `IOnResolveNativeLib` / `IOnResolveNativeFunction` | Hashlink VM and native resolution |
| `IOnHeroInit` / `IOnHeroUpdate` / `IOnHeroDispose` | Hero lifecycle |

Full list in `sources/ModCore/Events/Interfaces/`.

### Hashlink Hook Pattern

```csharp
// In IOnGameInit or IOnAfterLoadingAssets:
var hooks = HashlinkHooks.Instance;
hooks.CreateHook("tool.$Weapon", "create", Hook_WeaponCreate.Hook_create).Enable();

// Hook handler:
public delegate Weapon orig_create(Hero hero, InventItem item);
public static Weapon Hook_create(orig_create orig, Hero hero, InventItem item)
{
    // Call orig(...) to invoke the original game function
    // Return custom/modified value to override
}
```

### Config Pattern

```csharp
public class MyConfig
{
    public bool Enabled { get; set; } = true;
    public int Value { get; set; } = 42;
}

// Singleton, auto-loaded from JSON on startup, auto-saved on exit:
var config = new Config<MyConfig>("my_config_key");
config.Data.Enabled = false;
config.Save(); // Or wait for IOnSaveConfig
```

### Save Data Pattern

```csharp
var saveData = new SaveData<MyDataType>("unique_save_key");
// Automatically serialized/deserialized with game saves
// Implement IOnBeforeSavingModdedSave / IOnAfterLoadingModdedSave
```

---

## Testing

### Framework

- **xUnit v3** (`xunit.v3` NuGet, v4.0.4) on Microsoft.Testing.Platform
- **Test project**: `test/TestRunner/TestRunner.csproj`
- **Test mod**: `test/TestMod/` — compiled and loaded during integration tests
- **Custom framework**: `DCCMTestFramework` extending `XunitTestFramework` (handles rerun detection)
- **Benchmarks**: `test/Benchmark/` — BenchmarkDotNet project

### Configuration

- Single-threaded execution (`parallelizeAssembly: false`)
- Long test timeout: 600 seconds
- Tests require a Dead Cells installation: set `DEAD_CELLS_GAME_PATH` to the game root (see `test/TestRunner/GameContext.cs`)
- Tests are organized in separate files per area (e.g., `ExceptionTest.cs`, `GcTest.cs`, `HaxeProxyTest.cs`, `CustomHaxeTypeTest.cs`, `HlMixinTest.cs`, `ModLoaderTest.cs`, `GameProxyJitTest.cs`, `HarmonyXTest.cs`); see `test/TestRunner/`

### Test Patterns

```csharp
public class MyTest
{
    [Fact]
    public void MyTestMethod()
    {
        HashlinkMarshal.EnsureThreadRegistered(); // Required for HL ops
        Assert.True(condition);
        Assert.Equal(expected, actual);
    }
}
```

### Running Tests

```bash
dotnet test test/TestRunner/TestRunner.csproj
```

- Run tests with plain `dotnet test`; do not pass `--no-build` or `--no-restore`. The only exception is changes to a native library, which require rebuilding the native artifacts first.

---

## CI/CD (GitHub Actions)

**File**: `.github/workflows/build.yml`

### Jobs

1. **`build`** (matrix: win/linux × debug/release)
   - Setup .NET SDK (11) → download deps → build native + core + MDK + assets
   - Generate SPDX SBOM → attest artifacts

2. **`test`** (depends on build; Windows, debug, matrix: steam/gog)
   - Setup env → install MDK → `dotnet test`
   - Upload crash dumps on failure

3. **`benchmark`** (depends on build, windows)
   - Downloads build artifacts, copies `hlboot.dat`, runs BenchmarkDotNet

4. **`test-build-samples`** (depends on build, windows)
   - Install MDK → build all sample mods

5. **`sign-win`** (on tag push) — code-sign Windows artifacts via SignPath

6. **`publish-release`** (on tag push)
   - Pack artifacts → create GitHub Release with body from `latest-release.md`

---

## External Dependencies

### Git Submodules

| Path | Repository |
|---|---|
| `sources/native/3rd/hashlink` | `HaxeFoundation/hashlink` — HashLink VM |
| `sources/native/hdlls` | `dead-cells-core-modding/hdlls` — Custom HashLink DLLs |
| `sources/native/3rd/tinycc` | `dead-cells-core-modding/tinycc` — TinyCC fork |
| `sources/3rd/MonoMod` | `dead-cells-core-modding/MonoMod` (`android-support`) — Core detour/IL helpers and RuntimeDetour |

### Key NuGet Packages

| Package | Used For |
|---|---|
| `Mono.Cecil` 0.11.6 | IL manipulation |
| `HarmonyX` 2.16.1 | Harmony patch compatibility |
| `Serilog` 4.4.2 | Structured logging |
| `Newtonsoft.Json` 13.0.4 | JSON serialization |
| `Microsoft.Windows.CsWin32` 0.3.371 | Windows P/Invoke code gen |
| `Fody` 6.9.3 | Compile-time IL weaving |
| `SDL3-CS` 3.4.20 | SDL3 bindings |
| `SharpPdb` 1.0.4 | PDB parsing for native member scanner |
| `xunit.v3` 4.0.4 | Testing |

---

## Mod Development Contract

For mod projects consuming this framework:

### `.csproj` Properties

```xml
<ModName>MyMod</ModName>
<ModType>mod|library</ModType>
<ModMain>MyMod.MainClass</ModMain>
<AutoInstallMod>true</AutoInstallMod>        <!-- auto-copy to mods/ -->
<GenerateDiffCDB>true</GenerateDiffCDB>      <!-- modify game data (requires GameVersion) -->
<GenerateSinglePakFile>true</GenerateSinglePakFile>  <!-- single res.pak -->
<GameVersion>35</GameVersion>
<NoModCore>true</NoModCore>                  <!-- opt out of default ModCore references -->
<DCCMPlatform>desktop</DCCMPlatform>         <!-- desktop, mobile, or all (default when unset, with a warning); selects the MDK ref/<platform> assemblies such as GameProxy -->
```

`DCCMPlatform` defaults to `all` if not set. The MDK emits a build warning in that case and recommends setting it explicitly; use `desktop` for the previous desktop-only behavior.

Extra MSBuild items: `<ModDependency Include="..."/>`, `<ModTag Include="..."/>`, and
`<PackAssets Include="assets/**/*" RootInPak="my_mod"/>` for asset packing.

### `modinfo.json`

`modinfo.json` is generated by the MDK during build (`GenerateModInfo`, default on), merging
`ModName`, `Version`, `ModType`, `DCCMPlatform` (written as `platform`), tags, dependencies,
and executable/Pak metadata. Commit a hand-written `modinfo.json` only as an optional
template; it is merged with generated values.

### Entry Point Class

```csharp
public class MainClass(ModInfo info) : ModBase(info), IOnGameInit
{
    public override void Initialize()
    {
        Logger.Information("My mod loaded!");
    }

    void IOnGameInit.OnGameInit() { /* setup */ }
}
```

### NuGet Reference

```xml
<PackageReference Include="DeadCellsCoreModding.MDK" Version="1.0.1" />
```

---

## Common Patterns Quick Reference

| Pattern | How |
|---|---|
| **Module singleton** | `public class Foo : CoreModule<Foo>` → `Foo.Instance` |
| **Event broadcast** | `EventSystem.BroadcastEvent<IOnGameInit>()` |
| **Event with callback** | `EventSystem.BroadcastEvent<ISomeEvent, ISomeEvent.Callback>((a, b) => { ... })` |
| **Find receivers** | `EventSystem.FindReceivers<ModBase>()` |
| **Logging** | `Logger.Information("msg {var}", val)` |
| **Config** | `new Config<MyConfig>("key")` |
| **Save data** | `new SaveData<MyData>("key")` |
| **HL hook** | `HashlinkHooks.Instance.CreateHook("cls", "func", handler).Enable()` |
| **Haxe string** | `"hello".AsHaxeString()` |
| **Thread guard** | `Core.ThrowIfNotMainThread()` |
| **Rethrow across HL** | `ExceptionDispatchInfo.Capture(ex).Throw()` in hook manager |
| **Platform check** | `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()` |

---

## Commit Guidelines

### Rules

1. **Use English** for all commit messages
2. **Analyze actual diff content** file by file, group changes by functional module
3. **Carefully verify each module** before committing
4. **Choose the right type** — distinguish between:
   - `feat` — new feature or functionality
   - `fix` — bug fix
   - `chore` — maintenance, dependency updates, non-functional changes
   - `ci` — CI/CD pipeline changes (`.github/workflows/`, build scripts)
   - `refactor` — code restructuring without behavior change
5. **File access scope** is limited to the project root directory and its subdirectories (where `build.ps1` and `build.sh` live)
6. **HashlinkNET.\*** — `HashlinkNET.Bytecode` parses/edits bytecode and `HashlinkNET.Compiler` generates the `GameProxy` proxy assembly; pseudocode output is debug-only — note this context in relevant commits
7. **Subject line** should be concise and general, summarizing the change
8. **Body** should briefly summarize what changed in each module

### Commit Message Format

```
<type>: <subject>

<body>
```

Example:

```
feat(ModLoader): add support for nested mod dependencies

- ModLoader: resolve transitive dependencies from modinfo.json
- ModInfo: add optional "dependencies" field parsing
- SampleSimple: update modinfo.json to demonstrate nested deps
```

### Topic vs Body

- **Topic** (`<type>: <subject>`): one-line, 72 chars max, summarizes the entire change
- **Body**: bullet points per module, briefly describing what changed

### Pre-Commit Checklist

Before committing:
- Verify `git status` shows only intended files
- Review `git diff --staged` for unintended changes
- Ensure no secrets or credentials are staged
- Confirm all modified files are within the project root scope

---

## Release Info Guidelines

### Rules

1. **Compare HEAD vs last tag** diff (ignore commit messages), not the commit log
2. **Analyze actual diff content** file by file, group changes by functional module
3. **Classify as Feature or Fix** — carefully distinguish between them:
   - **Feature** — new functionality, enhancements, additions
   - **Fix** — bug fixes, corrections, regressions
4. **Each module gets one sentence** describing the purpose/effect
5. **Do not output file names or specific code changes** — describe at the module/behavior level
6. **File access scope** is limited to the project root directory and its subdirectories (where `build.ps1` and `build.sh` live)
7. **HashlinkNET.\*** — `HashlinkNET.Bytecode` parses/edits bytecode and `HashlinkNET.Compiler` generates the `GameProxy` proxy assembly; pseudocode output is debug-only — understand this context
8. **Commit messages are reference only** — a single commit may contain multiple changes; commits and changes may not correspond one-to-one
9. **Remove duplicate entries** — if a change appears in both Feature and Fix, keep it only in one
10. **Must ignore**: CI-related changes, git submodule changes, `latest-release.md` changes
11. **Version number** from `Directory.Build.props` (`<Version>x.x.x</Version>`)
12. **Bilingual output** — generate both English and Chinese versions
13. **Never use double quotes** — use single quotes instead
14. **Check word order** — ensure natural phrasing in both languages
15. **Must include SignPath code signing policy attribution** at the end of both EN and ZH release notes (see template below)

### Output Files

| File | Format |
|---|---|
| `bin/ReleaseInfo.en.md` | `# Release Notes - x.x.x` → `## Feature` → `## Fix` |
| `bin/ReleaseInfo.zh.md` | `# 更新说明` → `## Feature` → `## Fix` |
| `bin/ReleaseInfo.md` | Merged EN + ZH (not mixed; separate sections per language) |
| `bin/ModCoreVersion.txt` | Plain version number: `x.x.x` |

### ReleaseInfo.en.md Format

```
# Release Notes - <version>

## Feature

- ...

## Fix

- ...

---

**Code signing policy**: Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).
```

### ReleaseInfo.zh.md Format

```
# 更新说明

## Feature

- ...

## Fix

- ...

---

**代码签名政策**: 免费代码签名由 [SignPath.io](https://about.signpath.io) 提供，证书由 [SignPath Foundation](https://signpath.org) 颁发。
```

### Merged ReleaseInfo.md

- Keep Chinese and English **separate** (do not mix languages in one section)
- Verify word order is correct in both languages
- Delete or merge duplicate entries
- Unify entry structure while preserving natural phrasing
- Final output is ready for GitHub Release

### Post-Generation Checklist

- [ ] Compared HEAD vs last tag (not commits)
- [ ] Grouped by module, not by file
- [ ] Feature vs Fix correctly classified
- [ ] CI and submodule changes excluded
- [ ] `latest-release.md` changes excluded
- [ ] No double quotes anywhere
- [ ] No duplicate entries across Feature/Fix
- [ ] Bilingual output generated
- [ ] SignPath code signing policy attribution included in both EN and ZH
- [ ] `bin/ModCoreVersion.txt` written with version from `Directory.Build.props`

---

## OpenCode Integration

This project uses OpenCode with custom commands defined in `.opencode/commands/`:

- **`/commit`** — Generates conventional commit messages following the guidelines above, from diff analysis
- **`/release-info`** — Generates bilingual (EN/ZH) release notes comparing HEAD with last tag, excluding CI and submodule changes

---

## Development Workflow

- After implementing a change, re-read the code for simpler, clearer alternatives and remove redundant defensive checks introduced in the same change.
- After review and tests pass, commit the change automatically without asking. Commit only the files touched by this change. Do not commit if compilation fails or any test fails.
- If secrets, credentials, or other content that should not be committed may be included, stop and tell the user before committing.

## Documentation

- `README.md` is the project entry point and documentation index; `docs/` holds topic documents.
- When behavior changes, update the matching docs in the same change. When docs and code conflict, code is the source of truth; fix the docs in that change.
- Only the root `AGENTS.md` may use that name. Do not create another `AGENTS.md` or case variant anywhere else: Windows filenames are case-insensitive, so `docs/agents.md` would be loaded as agent instructions. Name topic docs with lowercase-hyphenated names.

---

## Rules for AI Agents

1. **Unsafe code is normal** — This project uses `unsafe` blocks, pointers, and native interop extensively. Do not flag or refactor these.

2. **Primary constructors are preferred** — Use `class Foo(Bar bar) : Base(bar)` syntax, not explicit constructors.

3. **Block-scoped namespaces** — Use `namespace X { ... }`, not file-scoped.

4. **XML-doc all public API** — Every public type, method, property, and interface needs a `<summary>` comment. Use `<inheritdoc/>` for overrides.

5. **Structured logging only** — `Logger.Information("msg {var}", val)`, never string interpolation in log messages.

6. **Event interfaces for lifecycle** — New lifecycle hooks go in `Events/Interfaces/` as interfaces. Modules implement them.

7. **Core modules use `[CoreModule]`** — All built-in framework services use `CoreModule<T>` with the attribute, not `ModBase`.

8. **Match existing priority conventions** — Module priorities are defined in `ModulePriorities.cs`. New modules should slot into the existing ordering.

9. **Never suppress nullable warnings project-wide** — Fix nullable issues, don't disable them.

10. **Tests require full runtime** — Integration tests need the Hashlink VM. Run via `dotnet test`, not standalone.

11. **Build with Cake Frosting, not plain `dotnet build`** — Use `build.ps1` or `build.sh` to invoke the full build pipeline.

12. **Document breaking changes in release notes** — API changes affecting mod authors must be noted.

13. **HashlinkNET.Compiler builds the `GameProxy` assembly** — `HashlinkNET.Bytecode` parses game HL bytecode and `HashlinkNET.Compiler` emits the C# proxy assembly consumed through `HaxeProxy`; pseudocode output is only an optional debug artifact (`GeneratePseudocodeAssembly`). Keep this context when changing codegen or proxies.

14. **Single JIT execution path** — The VM runs game bytecode only through Hashlink's JIT; there is no separate HLC/pseudocode execution path. Native bridge stubs are static assembly (`modcorenative/x64/stubs.asm` via NASM, `modcorenative/arm64/stubs.S` via clang), not generated at runtime; TinyCC is no longer used. HashlinkNET pseudocode output is debug-only. Native hooks, marshaling, and proxies target this path.

15. **Never clone dependencies into the project tree** — Dependency source clones must go to a temp directory outside the workspace (for example the OpenCode temp dir), never into the repo. Do not add clone directories, clone manifests, ignore rules, or AGENTS notes for them.

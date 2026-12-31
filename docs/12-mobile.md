# 12 · Mobile (Android) and `mobile_native`

## 1. `mobile_native` is the game-code input

`mobile_native/` is the external input directory for the Android game's HL/C-compiled
`libnative-lib.so`. It is not a DCCM build output and it is not committed: each `.so`
is the proprietary game binary and is ignored by Git. The directory is the **single
source of game code** for the mobile path.

A typical entry is `mobile_native/bilibili_3.5.17.so` (store/build prefix plus game
version). The selected file must match the game version installed on the device and
the generated mobile hlboot / `GameProxy`; do not mix versions.

`mobile_native/*.so` feeds three consumers:

1. **`GenerateMobileHlboot`** (`build/Tasks.cs`): runs `DCCMTool dehlc extract
   --normalize-enums` on every `mobile_native/*.so` and writes a metadata-only hlboot
   to `hlboots/mobile/<name>.dat`.
2. **`GenerateGameProxy`**: compiles `hlboots/mobile/*.dat` into the mobile proxy
   reference assembly `mdk/bin/ref/mobile/GameProxy.dll`, and merges it with the
   desktop proxy for the `all` target.
3. **Android runtime / test host**: the host finds and unpacks the installed original
   game APK, then passes the extracted `lib/arm64-v8a/libnative-lib.so` in
   `DCCM_ANDROID_HLC_NATIVE_PATH` and the extracted root in
   `DCCM_ANDROID_GAME_CACHE_ROOT`. `HlbootMobileModule` patches that file into
   `hlc_patch/patch_gamecode.so`, extracts a metadata hlboot from the patched bytes,
   and loads the patched code with `NativeLibrary.Load`. A custom host may instead
   place `libnative-lib.so` at `<CurrentNativeRoot>` as a fallback.

After the patch, `HlbootMobileModule` resolves the loaded module by name through
`Process.Modules` (`Native.GetModuleBaseAddress`) and raises
`IOnPatchingRuntimeGameCode`. The game-code `.so` is therefore both the bytecode
metadata source and the final loaded native game library on Android.

### Not the same as `bin/core/native/android-arm64`

`bin/core/native/android-arm64/` is produced by `BuildNative` for Android. It contains
DCCM's own native runtime and support libraries (`libhl.so`, `libhljit.so`,
`libmodcorenative.so`, `libSDL3.so`, `libopenal.so`, `libc++_shared.so`), the HL native
modules (`*.hdll`), and `nativemembers.json`. It is **not** the source of the game's
`libnative-lib.so`. A `libnative-lib.so` copied into that output directory is not a
build input for the mobile test app and must not be treated as one.

Because `mobile_native/` is user-provided, a full mobile build with no `.so` fails with
a clear error. `test/MobileTestApp` does not package `mobile_native/*.so`; it obtains
the game code at runtime from the original game APK passed by the host.

## 2. Mobile boot path

The Android host loads `ModCore` / `ModCore.Mobile` and calls
`Startup.StartGame()`. The framework side is shared with desktop (`Core.Initialize`,
preload modules, `Native.InitializeCore`), with the mobile platform module taking over
the platform-specific hooks:

1. `IOnFindingHlboot` → `HlbootMobileModule` resolves the game code from, in order:
   `DCCM_ANDROID_HLC_NATIVE_PATH`; or the fallback
   `<CurrentNativeRoot>/libnative-lib.so`.
   It emits `IOnPatchingGameCode`, patches the ELF, and returns metadata hlboot bytes.
2. `Native.InitializeCore()` / `Native.InitializeGame(metadataHlboot, out ctx)` start
   the Hashlink VM. `IOnCodeLoading` generates or loads `GameProxy.dll` from the
   metadata hlboot.
3. `IOnHashlinkVMReady` → `HlbootMobileModule` runs with higher priority than
   `HaxeProxyGeneratorModule`: it writes and loads `hlc_patch/patch_gamecode.so`,
   resolves its load base, broadcasts `IOnPatchingRuntimeGameCode`, and thereby
   backfills `hl_module->functions_ptrs` before HaxeProxy and normal modules are
   initialized.
4. `IOnStartGame` runs desktop or mobile `GameStartup`. Desktop invokes the Haxe entry
   closure; mobile invokes the HLC game code's `hl_entry_point`.

`HlbootMobileModule` is the mobile counterpart of the desktop `HlbootModule`. Desktop
uses `hlboot.dat` or the bytecode embedded in the game executable; Android uses the
game's HL/C `.so`, either supplied by the host or unpacked from the original game APK,
as the bytecode metadata source.

### Original APK cache

The upper-layer Android host locates the original game APK by the installed app label
`Dead Cells` (the Chinese localized name is used as a fallback), with known package names
as another fallback. It reads the APK
with `AlphaOmega.ApkReader` for the manifest version and file-name list, and extracts
the APK to `/storage/emulated/0/Dead Cells Core Modding/deadcells` while preserving the
paths inside the APK. The cache marker `.dccm-apk-cache.json` stores the game version
and a sorted list of file names; content hashes are not calculated. A cache hit
requires the same version, the same file-name list, and the extracted game-code
library. On a cache miss the old cache directory is replaced.

The host then exports:

- `DCCM_ANDROID_HLC_NATIVE_PATH`: `<cache>/lib/arm64-v8a/libnative-lib.so`
- `DCCM_ANDROID_GAME_CACHE_ROOT`: `<cache>`
- `DCCM_ANDROID_GAME_VERSION`: version read from the APK

`ModCore.Mobile` does not query the package manager and does not unpack the APK. Both
`Dead Cells Core Modding` and its `deadcells` child receive a `.nomedia` file so the
extracted assets stay out of the media gallery. Writing to the public directory
requires the host to hold `MANAGE_EXTERNAL_STORAGE`; if extraction fails, the host must
not set `DCCM_ANDROID_HLC_NATIVE_PATH`.

## 3. Runtime game-code patch

`GameCodeRuntimePatchModule` handles `IOnPatchingRuntimeGameCode` after the patched
game code has been loaded. It applies permanent native detours through the
`NativeHooks` module; the detours are intentionally never restored.

- Every native function in the game's native table (`GameCodeInfo.NativeFunctions`) is
  hooked from its game-code address to the pointer already resolved in the metadata
  `hl_module->functions_ptrs[index]`. This keeps DCCM's native overrides (for example
  `std.sys_print` / `std.sys_exit`) and the resolved hdll functions in control.
- Every remaining exported game-code function named `hl_*` that the bundled `libhl`
  also exports is hooked to that `libhl` function, redirecting the game code from its
  embedded Hashlink runtime copy to the bundled newer runtime.
- All non-native function pointers are copied from the game code's
  `hl_functions_ptrs` into `hl_module->functions_ptrs`, so the metadata module calls
  the actual HL/C-compiled game functions.
- The Android host keeps the bundled latest `libhl` but bridges its string-buffer
  entry points to the older Haxe calling convention used by the game's embedded
  runtime: old `toString` functions return Haxe String objects rather than raw UTF-16
  pointers, so `hl_buffer_val` / `hl_buffer_str` unwrap those objects before appending.
- The game code's `hl_type` GOT slots are repointed to the new metadata `hl_code`'s
  `hl_type*` values, and the old game-code type bodies are overwritten with the new
  `hl_type` contents. The game-code `hl_init_types` is detoured so these type writes
  are re-applied immediately after `hl_init_types` finishes; the trampoline calls the
  original `hl_init_types` first and never restores the detour.
- The game code's global GOT slots (`R_AARCH64_GLOB_DAT`) and absolute global
  references (`R_AARCH64_ABS64`) are repointed to the metadata module's
  `globals_data` slots, and existing global values are copied before redirection.
  Old `hl_type` pointers are registered as aliases of the new metadata types so
  objects created before redirection still resolve to a valid proxy type.

Native hooks run before the `hl_*` hook pass, so entries in the native table keep their
resolved native pointer instead of being replaced by the generic `libhl` export.

The mobile `GameStartup` (`ModCore.Mobile.Modules.GameStartup`) calls the loaded game
code's `hl_entry_point` directly. HLC's `fun$init` performs the pre-main global
initialization and the normal HLC path continues into the game main. The desktop
`GameStartup` remains in `ModCore.Desktop`. On Android, `GameBootModule` installs the same
`Hook__Boot.main` hook so `IOnBeforeGameInit` fires before the mobile game main, matching
the desktop lifecycle.

### Managed mobile native functions

`MobileNativeHdllModule` registers managed implementations with
`NativeModuleResolverModule.RegisterType` before the native table is resolved:

- `android`: asset lookups and reads are served from the extracted APK cache under
  `DCCM_ANDROID_GAME_CACHE_ROOT/assets`, including the file-descriptor API.
  Rooted file paths are also accepted so `FsPak` can load the core host `res.pak`
  copied into the app's private files directory.
- `mobile`: version, locale, memory, network, persistent-path and utility helpers come
  from the managed implementation instead of the empty hdll stubs. The persistent path
  is needed by `tool_DLC_loadRevocation`; with a valid path, `hxd.Save.load` catches the
  missing save file and the revocation check returns normally instead of hanging.
- `util` and `userprefs`: renderer/platform helpers and in-memory preference storage.
- `bilibili`: temporary startup behavior. `init` and `login` report success,
  `is_sdk_init`, `is_game_owner` and `is_dlc_owner` return true, and the other calls
  are accepted without starting a real payment or account flow. The registered Haxe
  auth/async closures are invoked with success results through `HaxeClosureInvoker`.

Managed-to-native closure wrappers only release the Hashlink GC blocking state when
the current thread is actually blocked, and restore it on return or exception unwind.
This is required when a managed mobile hdll callback synchronously invokes a Haxe
closure from an HLC native frame.
- `std.regexp_new_options`: a managed wrapper sanitizes malformed Haxe option strings
  before forwarding to the bundled libhl, avoiding a locale-parsing crash while the
  HLC string bridge is being stabilized.

## 4. Native packaging and host requirements

- `libhl.so`, `libhljit.so`, `libmodcorenative.so`, `libSDL3.so`, `libopenal.so`, and
  `libc++_shared.so` are prebuilt Android native libraries packaged in the APK.
- `*.hdll` and `nativemembers.json` are raw assets copied into the app's
  `<CurrentNativeRoot>` before startup.
- An empty Android host app needs `org.haxe.HashLinkActivity` for JNI and the SDL3
  Java classes because `libhl.so` and `libSDL3.so` call into their Java classes during
  `JNI_OnLoad`. `test/MobileTestApp` uses the official SDL 3.5.2 Java sources from
  `SDL3-3.5.2.aar` (`classes-sources.jar`), not handwritten SDL stubs.
- The test host launches a Java `org.dccm.mobiletest.DccmSdlActivity` subclass of
  `SDLActivity`. It keeps SDL's `SDLSurface` and SDL thread alive, while the DCCM
  runtime is started by the C# `DccmHostService` in the same process.

The manual test host is `test/MobileTestApp`. It directly references `ModCore` /
`ModCore.Mobile` and calls `Startup.StartGame()`, uses the prebuilt Android native
output, locates the installed original game APK through `PackageManager`, unpacks it
with `AlphaOmega.ApkReader`, and passes the extracted paths through the environment
variables above. The APK contains no game-code library. The test host declares
`MANAGE_EXTERNAL_STORAGE` and package-visibility queries. It disables
`ModCore.Mobile.Modules.GameStartup` when `dccm_start_game` is not set, so the default
run ends after the loading stage.

Starting the mobile test host through `adb` is an intentional design requirement, not
only a convenience. The test app skips the game ownership checks used by the retail
game, so it must not be redistributed or treated as a distributable application. Run
it only as a local development and verification tool through `adb`; do not ship its APK
as a user-facing build.

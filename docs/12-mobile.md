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
3. **Android runtime / test host**: stages the same `.so` as
   `<CurrentNativeRoot>/libnative-lib.so`. `HlbootMobileModule` patches it into
   `hlc_patch/patch_gamecode.so`, extracts a metadata hlboot from the patched bytes,
   and loads the patched code with `NativeLibrary.Load`.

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

Because `mobile_native/` is user-provided, a build with no `.so` fails with a clear
error. `test/MobileTestApp` accepts `DccmMobileGameCode` when several versions are
present; otherwise it uses the only `mobile_native/*.so`.

## 2. Mobile boot path

The Android host loads `ModCore` / `ModCore.Mobile` and calls
`Startup.StartGame()`. The framework side is shared with desktop (`Core.Initialize`,
preload modules, `Native.InitializeCore`), with the mobile platform module taking over
the platform-specific hooks:

1. `IOnFindingHlboot` → `HlbootMobileModule` reads
   `<CurrentNativeRoot>/libnative-lib.so` (the staged `mobile_native` file), emits
   `IOnPatchingGameCode`, patches the ELF, and returns metadata hlboot bytes.
2. `Native.InitializeCore()` / `Native.InitializeGame(metadataHlboot, out ctx)` start
   the Hashlink VM. `IOnCodeLoading` generates or loads `GameProxy.dll` from the
   metadata hlboot.
3. `IOnHashlinkVMReady` → `HlbootMobileModule` writes and loads
   `hlc_patch/patch_gamecode.so`, resolves its load base, and broadcasts
   `IOnPatchingRuntimeGameCode`.
4. After VM-ready modules, `IOnStartGame` runs the game entry point.

`HlbootMobileModule` is the mobile counterpart of the desktop `HlbootModule`. Desktop
uses `hlboot.dat` or the bytecode embedded in the game executable; Android uses the
game's HL/C `.so` from `mobile_native` as the bytecode metadata source.

## 3. Native packaging and host requirements

- `libhl.so`, `libhljit.so`, `libmodcorenative.so`, `libSDL3.so`, `libopenal.so`, and
  `libc++_shared.so` are prebuilt Android native libraries packaged in the APK.
- `*.hdll` and `nativemembers.json` are raw assets copied into the app's
  `<CurrentNativeRoot>` before startup.
- An empty Android host app needs minimal `org.haxe.HashLinkActivity` and SDL3 Java
  classes because `libhl.so` and `libSDL3.so` call into their Java classes during
  `JNI_OnLoad`. The real game already contains these classes.

The manual test host is `test/MobileTestApp`. It directly references `ModCore` /
`ModCore.Mobile` and calls `Startup.StartGame()`, uses the prebuilt Android native
output, and takes its game-code `.so` from `mobile_native/`. It disables
`ModCore.Modules.GameStartup` so the run ends after the loading stage.

# DCCM Mobile Test App

An Android arm64 host application for manually testing the DCCM mobile loading flow on a real device.

The app directly references `ModCore` / `ModCore.Mobile` and calls `Startup.StartGame()`. DCCM native libraries are prebuilt and packaged into the APK. The flow is stopped after loading by disabling the `ModCore.Mobile.Modules.GameStartup` core module, so the empty host app does not try to enter the game entry point.

At startup the host finds the installed original game APK (`重生细胞` / `Dead Cells`),
reads it with `AlphaOmega.ApkReader`, extracts it to
`/storage/emulated/0/Dead Cells Core Modding/deadcells` on the first launch, and reuses
the cache while the game version and APK file-name list stay unchanged. The host then
passes `DCCM_ANDROID_HLC_NATIVE_PATH`, `DCCM_ANDROID_GAME_CACHE_ROOT` and
`DCCM_ANDROID_GAME_VERSION` to DCCM. The cache has a `.nomedia` file so the gallery does
not index the extracted assets.

## Requirements

- .NET 11 SDK with the `net11.0-android` workload
- Android SDK and JDK
- The Android native output from `BuildNative --platform=android` under `bin/core/native/android-arm64`
- The MDK reference assemblies, normally created by the Android `BuildCore` pipeline

`mobile_native/` is only an input for generating the mobile metadata hlboot and the
mobile `GameProxy` during the full build. The test app does not bundle game code; it
unpacks the original game APK supplied by the host at runtime.

## Build

Prepare the Android native and managed outputs first:

```powershell
./build.ps1 --target=BuildCore --platform=android --configuration Release
```

Then build the app with an Android-enabled .NET SDK:

```powershell
dotnet build test/MobileTestApp/DccmMobileTestApp.csproj -c Release `
  -p:DCCMTargetPlatform=android `
  -p:DCCMTargetArch=arm64 `
  -p:AndroidSdkDirectory=<android-sdk> `
  -p:JavaSdkDirectory=<jdk>
```

`DCCMTargetPlatform` and `DCCMTargetArch` must be passed as global build properties so
the referenced `ModCore.Native` project (including transitive project references) is
compiled with the Android arm64 backend. The project fails early if they are missing.

The APK is written to:

```text
test/MobileTestApp/bin/Release/net11.0-android/dev.dccm.mobiletest-Signed.apk
```

The managed DCCM build uses `DCCMTargetPlatform=android` and `DCCMTargetArch=arm64`, so `ModCore.Native` is compiled with the Android arm64 backend.

## Run

```powershell
adb install -r test/MobileTestApp/bin/Release/net11.0-android/dev.dccm.mobiletest-Signed.apk
adb logcat -c
adb shell monkey -p dev.dccm.mobiletest 1
adb logcat -s DccmMobileTest
```

A successful loading flow logs:

```text
DccmMobileTest: mobiletest.dccm.start=begin
DccmMobileTest: mobiletest.dccm.start=returned:0
```

DCCM's log is written to the app's external files directory:

```text
/sdcard/Android/data/dev.dccm.mobiletest/files/logs/log_latest.log
```

It should contain the `Core.Version` / core module loading lines, `HlbootMobileModule` game-code patching and metadata generation, Haxe proxy generation and loading, and `ModCore.Startup Starting game`. The test disables `GameStartup` before calling `Startup.StartGame()`, so the final `IOnStartGame` event has no game-entry receiver and the call returns `0`.

To let the mobile `GameStartup` call the HLC `hl_entry_point` after the runtime patch, launch with:

```powershell
adb shell am start -n dev.dccm.mobiletest/org.dccm.mobiletest.DccmSdlActivity --ez dccm_start_game true
```

The default launch keeps both desktop and mobile `GameStartup` modules disabled for the
load-only test.

Launching this test app through `adb` is intentional. It skips the game ownership checks
that a normal installation would enforce, so the APK must not be redistributed or treated
as a distributable application. Use it only locally through `adb` for development and
verification.

To run the shared xUnit tests on Android, start the game path with the test runner enabled:

```powershell
adb shell am start -n dev.dccm.mobiletest/org.dccm.mobiletest.DccmSdlActivity --ez dccm_start_game true --ez dccm_run_tests true
```

The shared tests are built for Android into `TestRunnerShared.dll` and packaged as an APK asset.
They are not referenced by the app assembly: the host copies the asset to its private files
directory, loads the assembly only after DCCM has loaded the runtime `GameProxy`, and runs it
through xUnit v3. The test thread starts from `IOnBeforeGameInit`, the same lifecycle point used
by the desktop TestRunner (`Boot.main` before entering the original Haxe main). Android xUnit
results are written to:

```text
/sdcard/Android/data/dev.dccm.mobiletest/files/logs/xunit_results.txt
```

The desktop `TestRunner` still owns `GameContext`, `TestMod`, HarmonyX tests, and the
concurrency/GC-stress variants; those are not part of the shared Android set.

## Native and Java assets

- `libhl.so`, `libhljit.so`, `libmodcorenative.so`, `libSDL3.so`, `libopenal.so` and `libc++_shared.so` are packaged as Android native libraries from `bin/core/native/android-arm64`.
- `*.hdll` modules and `nativemembers.json` are packaged as raw assets and copied into the app's `core/native/android-arm64` directory before startup.
- No game code library is packaged in the APK. The host unpacks the original game APK and supplies the extracted `libnative-lib.so` and cache root through environment variables.
- `org/haxe/HashLinkActivity.java` is a minimal JNI bridge for the empty host. The
  `org/libsdl/app` Java files are the official SDL 3.5.2 sources from
  `SDL3-3.5.2.aar` (`classes-sources.jar`), not hand-written stubs. They are compiled
  with `Bind=false`.
- The launcher is the Java `DccmSdlActivity extends SDLActivity`. It owns the official
  `SDLSurface` and keeps the SDL thread alive. `DccmHostService` runs the C# DCCM startup
  in the same process. `dccm_start_game` is forwarded from the launcher intent to the
  service.

## Original game APK requirements

- Grant the test app **All files access** (`MANAGE_EXTERNAL_STORAGE`) before startup:

```powershell
adb shell appops set dev.dccm.mobiletest MANAGE_EXTERNAL_STORAGE allow
```

- The app manifest declares package-visibility queries for the original game's
  launcher intent and known package names. The host extracts the APK and sets
  `DCCM_ANDROID_HLC_NATIVE_PATH`, `DCCM_ANDROID_GAME_CACHE_ROOT` and
  `DCCM_ANDROID_GAME_VERSION` before `Startup.StartGame()`; `ModCore.Mobile` itself
  does not search for or unpack the APK.
- The first extraction copies roughly 1.7 GB and takes about a minute on the test
  device. Later launches reuse the cache when the version and file-name list match.

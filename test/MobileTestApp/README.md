# DCCM Mobile Test App

An Android arm64 host application for manually testing the DCCM mobile loading flow on a real device.

The app directly references `ModCore` / `ModCore.Mobile` and calls `Startup.StartGame()`. DCCM native libraries are prebuilt and packaged into the APK. The flow is stopped after loading by disabling the `ModCore.Mobile.Modules.GameStartup` core module, so the empty host app does not try to enter the game entry point.

## Requirements

- .NET 11 SDK with the `net11.0-android` workload
- Android SDK and JDK
- The Android native output from `BuildNative --platform=android` under `bin/core/native/android-arm64`
- The game's mobile code native library under `mobile_native/`, for example `mobile_native/bilibili_3.5.17.so`
- The MDK reference assemblies, normally created by the Android `BuildCore` pipeline

`mobile_native/` is the external game-code input directory: it holds the HL/C compiled
`libnative-lib.so` from the Android game (ignored by Git). The build picks the only
`mobile_native/*.so` file; when several versions are present, select one explicitly with
`DccmMobileGameCode`:

```powershell
dotnet build test/MobileTestApp/DccmMobileTestApp.csproj -c Release `
  -p:DccmMobileGameCode=.\mobile_native\bilibili_3.5.17.so
```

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
adb shell am start -n dev.dccm.mobiletest/crc6460de1def1bd676ed.MainActivity --ez dccm_start_game true
```

The default launch keeps both desktop and mobile `GameStartup` modules disabled for the
load-only test.

## Native and Java assets

- `libhl.so`, `libhljit.so`, `libmodcorenative.so`, `libSDL3.so`, `libopenal.so` and `libc++_shared.so` are packaged as Android native libraries from `bin/core/native/android-arm64`.
- `*.hdll` modules and `nativemembers.json` are packaged as raw assets and copied into the app's `core/native/android-arm64` directory before startup.
- The game's `mobile_native/*.so` is packaged as `libnative-lib.bin` (the Android asset packager treats a `.so` under `Assets` as a native library) and copied back to `libnative-lib.so` at runtime. `bin/core/native/android-arm64/` is DCCM's own native output; it is not the source of the game code.
- The `org/haxe` and `org/libsdl/app` Java classes are minimal JNI stubs for the empty host app. The real game already contains `HashLinkActivity` and the SDL classes; without them `libhl.so` and `libSDL3.so` abort during `JNI_OnLoad`.

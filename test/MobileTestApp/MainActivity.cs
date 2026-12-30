using Android.App;
using Android.Util;
using ModCore;

[assembly: UsesPermission("android.permission.MANAGE_EXTERNAL_STORAGE")]

namespace DccmMobileTestApp
{
    [Activity(Label = "DCCM Mobile Test", MainLauncher = true)]
    public class MainActivity : Activity
    {
        private const string Tag = "DccmMobileTest";
        private static int started;

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            if (Interlocked.Exchange(ref started, 1) != 0)
            {
                return;
            }
            InitializeSdlJava();
            new Thread(Run).Start();
        }

        private void InitializeSdlJava()
        {
            try
            {
                Java.Lang.JavaSystem.LoadLibrary("SDL3");
                var sdlClass = Java.Lang.Class.ForName("org.libsdl.app.SDL");
                var setup = sdlClass.GetMethod("setupJNI", new Java.Lang.Class[0]);
                setup.Invoke(null, new Java.Lang.Object[0]);
                var initialize = sdlClass.GetMethod("initialize", new Java.Lang.Class[0]);
                initialize.Invoke(null, new Java.Lang.Object[0]);
                var activityClass = Java.Lang.Class.ForName("android.app.Activity");
                var setContext = sdlClass.GetMethod("setContext", new[] { activityClass });
                setContext.Invoke(null, new Java.Lang.Object[] { this });
                Log.Info(Tag, "sdl.javaInit=ok");
            }
            catch (Exception ex)
            {
                Log.Info(Tag, "sdl.javaInit=FAIL " + ex);
            }
        }

        private void Run()
        {
            try
            {
                RunCore();
            }
            catch (Exception ex)
            {
                Log.Info(Tag, "FAIL " + ex);
            }
        }

        private static void LogLine(string text) => Log.Info(Tag, "mobiletest." + text);

        private static (string Apk, string? Version)? FindOriginalGameApk()
        {
            var pm = Application.Context.PackageManager;
            if (pm == null)
            {
                return null;
            }

            var packages = new HashSet<string>(StringComparer.Ordinal);
            var intent = new Android.Content.Intent(Android.Content.Intent.ActionMain);
            intent.AddCategory(Android.Content.Intent.CategoryLauncher);
            var activities = pm.QueryIntentActivities(intent, 0);
            if (activities != null)
            {
                foreach (var activity in activities)
                {
                    var label = activity.LoadLabel(pm)?.ToString() ?? "";
                    if (!label.Contains("重生细胞", StringComparison.Ordinal) &&
                        !label.Contains("Dead Cells", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var packageName = activity.ActivityInfo?.PackageName;
                    if (!string.IsNullOrEmpty(packageName))
                    {
                        packages.Add(packageName);
                    }
                }
            }

            foreach (var known in new[]
                     {
                         "com.bilibili.deadcells.mobile",
                         "com.playdigious.deadcells.mobile",
                         "com.playdigious.deadcells",
                     })
            {
                packages.Add(known);
            }

            foreach (var package in packages)
            {
                try
                {
                    var info = pm.GetApplicationInfo(package, 0);
                    var apk = info?.SourceDir;
                    if (string.IsNullOrEmpty(apk) || !File.Exists(apk))
                    {
                        continue;
                    }

                    var version = pm.GetPackageInfo(package, 0)?.VersionName;
                    return (apk, version);
                }
                catch (Android.Content.PM.PackageManager.NameNotFoundException)
                {
                }
            }

            return null;
        }

        private void CopyAsset(string assetName, string destination)
        {
            using var input = Assets!.Open(assetName);
            using var output = File.Create(destination);
            input.CopyTo(output);
        }

        private void RunCore()
        {
            var filesDir = FilesDir!.AbsolutePath;
            var externalFiles = GetExternalFilesDir(null)?.AbsolutePath ?? filesDir;
            var logsDir = Path.Combine(externalFiles, "logs");
            Directory.CreateDirectory(logsDir);

            LogLine($"app.base={AppContext.BaseDirectory}");
            LogLine($"filesDir={filesDir}");
            LogLine($"externalFiles={externalFiles}");
            LogLine($"externalStorageManager={OperatingSystem.IsAndroidVersionAtLeast(30) && Android.OS.Environment.IsExternalStorageManager}");

            // Keep the device logs accessible to adb and stop after the loading flow, before
            // GameStartup would invoke the game entry point in this empty host app.
            Environment.SetEnvironmentVariable("DCCM_OverridePath_CORE_LOGS", logsDir);
            var startGame = Intent?.GetBooleanExtra("dccm_start_game", false) == true;
            Environment.SetEnvironmentVariable("DCCM_DISABLE_CORE_MODULES",
                startGame
                    ? "ModCore.Desktop.Modules.GameStartup"
                    : "ModCore.Desktop.Modules.GameStartup;ModCore.Mobile.Modules.GameStartup");
            LogLine($"startGame={startGame}");

            var nativeRoot = Path.Combine(AppContext.BaseDirectory, "core", "native", "android-arm64");
            Directory.CreateDirectory(nativeRoot);
            CopyAsset("dccm/nativemembers.json", Path.Combine(nativeRoot, "nativemembers.json"));

            var assetNames = Assets!.List("dccm") ?? [];
            foreach (var assetName in assetNames)
            {
                if (assetName.EndsWith(".hdll", StringComparison.OrdinalIgnoreCase))
                {
                    CopyAsset("dccm/" + assetName, Path.Combine(nativeRoot, assetName));
                }
            }

            LogLine($"nativeRoot={nativeRoot}");

            var gameApk = FindOriginalGameApk();
            if (gameApk != null)
            {
                Environment.SetEnvironmentVariable("DCCM_ANDROID_GAME_APK", gameApk.Value.Apk);
                LogLine($"gameApk={gameApk.Value.Apk}");
                LogLine($"gameVersion={gameApk.Value.Version}");
                if (AndroidGameApkCache.Prepare(
                        gameApk.Value.Apk,
                        gameApk.Value.Version,
                        out var gameCacheRoot,
                        out var gameCodePath,
                        out var gameCacheVersion))
                {
                    Environment.SetEnvironmentVariable("DCCM_ANDROID_GAME_CACHE_ROOT", gameCacheRoot);
                    Environment.SetEnvironmentVariable("DCCM_ANDROID_HLC_NATIVE_PATH", gameCodePath);
                    Environment.SetEnvironmentVariable("DCCM_ANDROID_GAME_VERSION", gameCacheVersion);
                    LogLine($"gameCache={gameCacheRoot}");
                    LogLine($"gameCode={gameCodePath}");
                    LogLine($"gameCacheVersion={gameCacheVersion}");
                }
                else
                {
                    LogLine("gameCache=failed");
                }
            }
            else
            {
                LogLine("gameApk=not-found");
            }

            var cacheRoot = Path.Combine(AppContext.BaseDirectory, "cache");
            if (Directory.Exists(cacheRoot))
            {
                Directory.Delete(cacheRoot, true);
            }

            ContextConfig.Config = ContextConfig.Config with
            {
                consoleOutput = false,
                disableWorkerProcessUtils = true,
                suppressFatalWindows = true,
                dontStartAsDeadCells = true,
            };

            LogLine("dccm.start=begin");
            var result = Startup.StartGame();
            LogLine($"dccm.start=returned:{result}");
        }
    }
}

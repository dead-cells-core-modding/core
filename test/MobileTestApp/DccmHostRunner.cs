using Android.Content;
using Android.Util;
using ModCore;
using ModCore.Events;
using ModCore.Events.Interfaces.Game;

[assembly: Android.App.UsesPermission("android.permission.MANAGE_EXTERNAL_STORAGE")]

namespace DccmMobileTestApp
{
    internal static class DccmHostRunner
    {
        public const string Tag = "DccmMobileTest";

        private sealed class TestGameContext( string testAssemblyPath, string resultsPath )
            : IEventReceiver, IOnBeforeGameInit
        {
            private readonly ManualResetEventSlim beforeGameInit = new(false);

            public void StartTestThread()
            {
                new Thread(() =>
                {
                    beforeGameInit.Wait();
                    SharedTestRunner.Run(testAssemblyPath, resultsPath);
                })
                {
                    Name = "DCCM xUnit Test Thread",
                    IsBackground = true,
                }.Start();
            }

            void IOnBeforeGameInit.OnBeforeGameInit()
            {
                beforeGameInit.Set();
                while (true)
                {
                    Thread.Yield();
                }
            }
        }

        public static void Run( Context context, bool startGame, bool runTests )
        {
            try
            {
                RunCore(context, startGame, runTests);
            }
            catch (Exception ex)
            {
                Log.Info(Tag, "FAIL " + ex);
            }
        }

        private static void LogLine( string text )
        {
            Log.Info(Tag, "mobiletest." + text);
        }

        private static (string Apk, string? Version)? FindOriginalGameApk( Context context )
        {
            var pm = context.PackageManager;
            if (pm == null)
            {
                return null;
            }

            var packages = new HashSet<string>(StringComparer.Ordinal);
            var intent = new Intent(Intent.ActionMain);
            intent.AddCategory(Intent.CategoryLauncher);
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

        private static void CopyAsset( Context context, string assetName, string destination )
        {
            using var input = context.Assets!.Open(assetName);
            using var output = File.Create(destination);
            input.CopyTo(output);
        }

        private static void RunCore( Context context, bool startGame, bool runTests )
        {
            var filesDir = context.FilesDir!.AbsolutePath;
            var externalFiles = context.GetExternalFilesDir(null)?.AbsolutePath ?? filesDir;
            var logsDir = Path.Combine(externalFiles, "logs");
            Directory.CreateDirectory(logsDir);

            LogLine($"app.base={AppContext.BaseDirectory}");
            LogLine($"filesDir={filesDir}");
            LogLine($"externalFiles={externalFiles}");
            LogLine($"externalStorageManager={OperatingSystem.IsAndroidVersionAtLeast(30) && Android.OS.Environment.IsExternalStorageManager}");

            // Keep the device logs accessible to adb and optionally stop after the loading flow.
            Environment.SetEnvironmentVariable("DCCM_OverridePath_CORE_LOGS", logsDir);
            Environment.SetEnvironmentVariable("DCCM_DISABLE_CORE_MODULES",
                runTests
                    ? "ModCore.Desktop.Modules.GameStartup"
                    : startGame
                    ? "ModCore.Desktop.Modules.GameStartup;ModCore.Modules.CDBManager;ModCore.Modules.FsPak;ModCore.Modules.Game;ModCore.Modules.GetText;ModCore.Modules.MenuModule;ModCore.Modules.SaveManager;ModCore.Modules.Internals.AtlasRefresherModule;ModCore.Modules.Internals.HxbitModule;ModCore.Modules.Internals.Game.GameAchievementsModule;ModCore.Modules.Internals.Game.GameBootModule;ModCore.Modules.Internals.Game.GameCDBModule;ModCore.Modules.Internals.Game.GameMiscModule;ModCore.Modules.Internals.Game.GameSaveModule;ModCore.Modules.Internals.Game.GameSplashModule"
                    : "ModCore.Desktop.Modules.GameStartup;ModCore.Mobile.Modules.GameStartup");
            LogLine($"startGame={startGame}");
            LogLine($"runTests={runTests}");
            if (runTests && !startGame)
            {
                throw new InvalidOperationException("dccm_run_tests requires dccm_start_game=true.");
            }

            var nativeRoot = Path.Combine(AppContext.BaseDirectory, "core", "native", "android-arm64");
            Directory.CreateDirectory(nativeRoot);
            CopyAsset(context, "dccm/nativemembers.json", Path.Combine(nativeRoot, "nativemembers.json"));

            var assetNames = context.Assets!.List("dccm") ?? [];
            foreach (var assetName in assetNames)
            {
                if (assetName.EndsWith(".hdll", StringComparison.OrdinalIgnoreCase))
                {
                    CopyAsset(context, "dccm/" + assetName, Path.Combine(nativeRoot, assetName));
                }
            }

            var testAssemblyPath = Path.Combine(AppContext.BaseDirectory, "tests", "TestRunnerShared.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(testAssemblyPath)!);
            CopyAsset(context, "dccm/TestRunnerShared.dll", testAssemblyPath);

            LogLine($"nativeRoot={nativeRoot}");

            var gameApk = FindOriginalGameApk(context);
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

            TestGameContext? testGameContext = null;
            if (runTests)
            {
                testGameContext = new TestGameContext(testAssemblyPath, Path.Combine(logsDir, "xunit_results.txt"));
                EventSystem.AddReceiver(testGameContext);
                testGameContext.StartTestThread();
            }

            LogLine("dccm.start=begin");
            var result = Startup.StartGame();
            LogLine($"dccm.start=returned:{result}");
        }
    }
}

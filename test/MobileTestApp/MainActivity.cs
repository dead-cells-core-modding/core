using Android.App;
using Android.Util;
using ModCore;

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
            new Thread(Run).Start();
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
            CopyAsset("dccm/libnative-lib.bin", Path.Combine(nativeRoot, "libnative-lib.so"));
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

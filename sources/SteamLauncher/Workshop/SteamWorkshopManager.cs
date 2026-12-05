using Newtonsoft.Json.Linq;
using Serilog;
using SteamLauncher.Platform;
using Steamworks;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace SteamLauncher.Workshop
{
    /// <summary>
    /// Steam Workshop manager — handles Steam API initialization, DCCM Workshop download/update, Shell self-update, and ModCore version check
    /// </summary>
    internal class SteamWorkshopManager
    {
        public const uint MAPI_PFID = 3633185550;

        private readonly string _gameRoot;
        private static ILogger Logger => Log.Logger;

        /// <summary>
        /// Represents the result of a SteamWork operation
        /// </summary>
        public enum SteamWorkResult
        {
            /// <summary>Completed successfully</summary>
            Success,
            /// <summary>Shell self-update required</summary>
            ShellUpdateRequired,
            /// <summary>Steam API verification skipped</summary>
            NoVerifySkipped
        }

        public SteamWorkshopManager(string gameRoot)
        {
            _gameRoot = gameRoot;
        }

        private async Task<bool> IsDCCMMod( PublishedFileId_t id )
        {
            var state = (EItemState)SteamUGC.GetItemState(id);
            if (!state.HasFlag(EItemState.k_EItemStateInstalled) && !state.HasFlag(EItemState.k_EItemStateDownloadPending))
            {
                SteamUGC.DownloadItem(id, true);
                await Task.Delay(500);
            }
            while (state.HasFlag(EItemState.k_EItemStateDownloading) || state.HasFlag(EItemState.k_EItemStateDownloadPending))
            {
                state = (EItemState)SteamUGC.GetItemState(id);
                await Task.Delay(100);
            }
            if (!state.HasFlag(EItemState.k_EItemStateInstalled))
            {
                return false;
            }
            if (!SteamUGC.GetItemInstallInfo(id, out _, out var root, 512, out _))
            {
                return false;
            }
            if (File.Exists(Path.Combine(root, "modinfo.json")))
            {
                return true;
            }
            return false;
        }


        /// <summary>
        /// Categorizes Steam UGC subscriptions into mods and plugins, and sets corresponding environment variables
        /// </summary>
        public async Task FindMods()
        {
            Logger.Information("Finding mods...");

            var count = SteamUGC.GetNumSubscribedItems(false);

            var items = new PublishedFileId_t[count];

            SteamUGC.GetSubscribedItems(items, count, false);

            Logger.Information("Checking mods...");
            foreach (var v in items)
            {
                if (await IsDCCMMod(v)) // Check DCCM mods only
                {
                    SteamUGC.DownloadItem(v, true); 
                }
            }

            foreach (var v in items)
            {
                var state = (EItemState)SteamUGC.GetItemState(v);
                if (!state.HasFlag(EItemState.k_EItemStateSubscribed))
                {
                    continue;
                }
                if (state.HasFlag(EItemState.k_EItemStateDownloading) ||
                    state.HasFlag(EItemState.k_EItemStateDownloadPending))
                {
                    while (state.HasFlag(EItemState.k_EItemStateDownloading) ||

                           state.HasFlag(EItemState.k_EItemStateDownloadPending))
                    {
                        await Task.Delay(100);
                        state = (EItemState)SteamUGC.GetItemState(v);
                    }
                    continue;
                }
            }

            List<string> mods = [];
            List<string> plugins = [];

            foreach (var v in items)
            {
                if (SteamUGC.GetItemInstallInfo(v, out var _, out var modPath, 1024, out _))
                {
                    var modinfoPath = Path.Combine(modPath, "modinfo.json");
                    if (!File.Exists(modinfoPath))
                    {
                        continue;
                    }
                    var info = (JObject)JToken.Parse(File.ReadAllText(modinfoPath));

                    Logger.Information("Found workshop mod: {name} {path}", info["name"]?.ToString(), modinfoPath);

                    if (info["type"]?.ToString() == "plugin")
                    {
                        plugins.Add(modPath);
                    }
                    else
                    {
                        mods.Add(modPath);
                    }
                }
            }
            Environment.SetEnvironmentVariable("DCCM_EXTRA_PLUGINS_PATHS", string.Join(';', plugins));
            Environment.SetEnvironmentVariable("DCCM_EXTRA_MODS_PATHS", string.Join(';', mods));
        }

        /// <summary>
        /// Initializes the Steam API — refactored goto retry loop into a while loop
        /// </summary>
        private async Task InitSteamAPI(bool noVerify)
        {
            bool firstAttempt = true;

            while (true)
            {
                var initResult = SteamAPI.InitEx(out var err);

                if (noVerify &&
                    initResult != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                {
                    throw new InvalidOperationException("Failed to init Steam API.");
                }

                if (firstAttempt)
                {
                    Logger.Information("First attempt to load steam api: {status} {err}", initResult, err);
                }

                if (initResult == ESteamAPIInitResult.k_ESteamAPIInitResult_NoSteamClient)
                {
                    if (firstAttempt)
                    {
                        firstAttempt = false;
                        Logger.Information("Launching steam...");
                        Process.Start(new ProcessStartInfo("steam://run")
                        {
                            UseShellExecute = true,
                        });
                    }
                    await Task.Delay(500);
                    continue;
                }

                if (initResult == ESteamAPIInitResult.k_ESteamAPIInitResult_FailedGeneric ||
                    initResult == ESteamAPIInitResult.k_ESteamAPIInitResult_VersionMismatch)
                {
                    if ((err.StartsWith("No ", StringComparison.OrdinalIgnoreCase) && firstAttempt) ||
                         initResult == ESteamAPIInitResult.k_ESteamAPIInitResult_VersionMismatch )
                    {
                        //Wrong Steam installation
                        //https://github.com/rlabrecque/Steamworks.NET/issues/775
                        Logger.Warning("Wrong Steam installation. This usually means your Steam version is too old. Please try reinstalling Steam!");
                        throw new InvalidOperationException("Wrong Steam installation. Please try reinstalling Steam!");
                    }
                    firstAttempt = false;
                    await Task.Delay(1000);
                    continue;
                }

                if (initResult != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                {
                    Logger.Error("Failed to initialize Steam API: {Error} ({StateCode})", err, initResult);
                    throw new InvalidOperationException(err);
                }

                // Initialization succeeded, exit loop
                break;
            }
        }

        /// <summary>
        /// Executes the Steam Workshop workflow: download/update DCCM, Shell self-update check, ModCore version check
        /// </summary>
        /// <returns>Operation result status</returns>
        public async Task<SteamWorkResult> SteamWork(bool noVerify)
        {
            Environment.SetEnvironmentVariable("SteamAPPId", "588650");

            Logger.Information("Trying to load steam api");

            try
            {
                await InitSteamAPI(noVerify).WaitAsync(TimeSpan.FromSeconds(30));
            }
            catch (Exception)
            {
                Logger.Error("Unable to initialize SteamAPI. Please ensure Steam is running and you own the game.");
                if (noVerify)
                {
                    return SteamWorkResult.NoVerifySkipped;
                }
                throw;
            }

            SteamUGC.SubscribeItem(new(MAPI_PFID));
            SteamUGC.DownloadItem(new(MAPI_PFID), true);

            await Task.Delay(100);

            bool disableUpdater = false;
            while (true)
            {
                _WHILE_RE_TRY:
                await Task.Delay(100);

                var state = (EItemState)SteamUGC.GetItemState(new(MAPI_PFID));

                if (state.HasFlag(EItemState.k_EItemStateDownloading) ||
                    state.HasFlag(EItemState.k_EItemStateDownloadPending))
                {
                    Logger.Information("DCCM is downloading...");
                    while (state.HasFlag(EItemState.k_EItemStateDownloading) ||
                           state.HasFlag(EItemState.k_EItemStateDownloadPending))
                    {
                        await Task.Delay(500);
                        state = (EItemState)SteamUGC.GetItemState(new(MAPI_PFID));
                    }
                    continue;
                }

                if (!state.HasFlag(EItemState.k_EItemStateSubscribed))
                {
                    SteamUGC.SubscribeItem(new(MAPI_PFID));
                    await Task.Delay(1000);
                    continue;
                }

                if (!state.HasFlag(EItemState.k_EItemStateInstalled))
                {
                    SteamUGC.DownloadItem(new(MAPI_PFID), true);

                    if (!state.HasFlag(EItemState.k_EItemStateDisabledLocally))
                    {
                        Logger.Warning("DCCM is not installed.");
                        continue;
                    }
                    Logger.Warning("Auto-updater is disabled.");
                    disableUpdater = true;
                }

                if (state.HasFlag(EItemState.k_EItemStateNeedsUpdate))
                {
                    Logger.Information("DCCM needs update.");
                    SteamUGC.DownloadItem(new(MAPI_PFID), true);
                    continue;
                }

                if (!SteamUGC.GetItemInstallInfo(new(MAPI_PFID), out _, out var mapiRoot, 1024, out _))
                {
                    Logger.Warning("DCCM is not installed.");
                    continue;
                }

                var mapiFolder = Path.Combine(mapiRoot, PlatformServices.Current.Name);

                Logger.Information("DCCM Workshop Version Path: {path}", mapiFolder);

                // Check Shell self-update
                var shellPath = Path.Combine(mapiFolder, "content", "core", "host", "startup", "steam", "deadcells.exe");
                if (File.Exists(shellPath))
                {
                    var ws_shellVer = System.Version.Parse(
                        FileVersionInfo.GetVersionInfo(shellPath).FileVersion!);
                    var cur_shellVer = System.Version.Parse(
                        FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).FileVersion!);
                    Logger.Information("Current Shell Version: {ver}", cur_shellVer);
                    Logger.Information("Workshop Shell Version: {ver}", ws_shellVer);

                    if (ws_shellVer > cur_shellVer)
                    {
                        Logger.Information("Updating Shell to Workshop Version...");
                        Process.Start(shellPath, ["--update",
                            Environment.ProcessId.ToString(),
                            Environment.ProcessPath!]);
                        return SteamWorkResult.ShellUpdateRequired;
                    }
                }

                var mccv_path = Path.Combine(mapiFolder, "content", "ModCoreVersion.txt");
                var filelist_path = Path.Combine(mapiRoot, "FileList.txt");

                if (!File.Exists(mccv_path) || !File.Exists(filelist_path))
                {
                    Logger.Warning("DCCM is not installed.");
                    SteamUGC.DownloadItem(new(MAPI_PFID), true);
                    continue;
                }

                var files = File.ReadAllLines(filelist_path);

                foreach (var v in files)
                {
                    if (string.IsNullOrWhiteSpace(v))
                    {
                        continue;
                    }

                    if (!File.Exists(Path.Combine(mapiRoot, v)))
                    {
                        Logger.Warning("DCCM is corrupted.");
                        await Task.Delay(1000);
                        goto _WHILE_RE_TRY;
                    }
                }

                var mccv = System.Version.Parse(File.ReadAllText(mccv_path).Trim());
                var cur_mccv_path = Path.Combine(_gameRoot, "coremod", "ModCoreVersion.txt");

                var needUpdateModCore = false;

                Logger.Information("Workshop DCCM Version: {ver}", mccv);


                if (File.Exists(cur_mccv_path))
                {
                    var cur_mccv = System.Version.Parse(File.ReadAllText(cur_mccv_path).Trim());

                    Logger.Information("Current DCCM Version: {ver}", cur_mccv);

                    if (mccv > cur_mccv)
                    {
                        if (!disableUpdater)
                        {
                            Logger.Information("Updating DCCM...");
                            needUpdateModCore = true;
                        }
                        else
                        {
                            Logger.Warning("Skip update");

                            Environment.SetEnvironmentVariable("DCCM_STEAMWORKSHOP_REQUIRE_UPDATE", mccv.ToString());
                        }
                    }
                }
                else
                {
                    Logger.Information("Installing DCCM...");
                    needUpdateModCore = true;
                }
                

                if (needUpdateModCore)
                {
                    static void CopyDir(DirectoryInfo src, DirectoryInfo dst)
                    {
                        dst.Create();

                        foreach (var fi in src.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly))
                        {
                            if (fi is FileInfo f)
                            {
                                if (f.Name == "ModCoreVersion.txt" ||
                                    f.Name == "deadcells.exe" ||
                                    f.Name == "deadcells" ||
                                    f.Name == "deadcells.pdb")
                                {
                                    continue;
                                }
                                var tf = Path.GetFullPath(Path.Combine(dst.FullName, f.Name));
                                f.CopyTo(tf, true);
                            }
                            else if (fi is DirectoryInfo d)
                            {
                                CopyDir(d, new(Path.Combine(dst.FullName, d.Name)));
                            }
                        }
                    }

                    CopyDir(new(Path.Combine(mapiFolder, "content")), new(Path.Combine(_gameRoot, "coremod")));

                    File.WriteAllText(Path.Combine(_gameRoot, "coremod", "ModCoreVersion.txt"), mccv.ToString());
                }

                Environment.SetEnvironmentVariable("DOTNET_ROOT", Path.Combine(mapiFolder, ".dotnet"));

                await FindMods();

                Environment.SetEnvironmentVariable("DCCM_STEAMWORKSHOP_ENABLED", "true");

                SteamAPI.Shutdown();

                return SteamWorkResult.Success;
            }
        }
    }
}

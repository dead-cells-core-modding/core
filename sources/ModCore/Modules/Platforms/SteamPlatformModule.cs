using dc.achievements;
using dc.hl.types;
using dc.ui;
using Hashlink.Proxy;
using Hashlink.Proxy.Clousre;
using HaxeProxy.Runtime;
using ModCore.Events;
using ModCore.Events.Interfaces.Game;
using ModCore.Menu;
using ModCore.Mods;
using ModCore.Storage;
using ModCore.Utilities;
using MonoMod.RuntimeDetour;
using Steamworks;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Modules.Platforms
{
    internal class SteamPlatformModule : Module<SteamPlatformModule>,
        IOnGameExit
    {
        public const uint MAPI_PFID = 3633185550;
        private readonly Hook steamAPIInitHook;
        private delegate ESteamAPIInitResult Orig_SteamAPI_InitEx( out string? err );
        private ESteamAPIInitResult Hook_SteamAPI_InitEx( Orig_SteamAPI_InitEx orig, out string? err )
        {
            try
            {
                InteropHelp.TestIfAvailableClient();

                err = null;
                return ESteamAPIInitResult.k_ESteamAPIInitResult_OK;
            }
            catch
            {

            }
            return orig(out err);
        }

        public SteamPlatformModule()
        {
            HashlinkHooks.Instance.CreateHook("steam.$Api", "sync", Hook__Api_sync, true);
            HashlinkHooks.Instance.CreateHook("achievements.SteamAchievementManager", "unlock", Hook_SteamAchievementManager_unlock, true);
            HashlinkHooks.Instance.CreateHook("achievements.SteamAchievementManager", "isUnlocked", Hook_SteamAchievementManager_isUnlocked, true);
            HashlinkHooks.Instance.CreateHook("tool.mod.ModManager", "getMods", Hook_ModManager_getMods, true);
            HashlinkHooks.Instance.CreateHook("ui.Options", "showMods", Hook_Options_showMods, true);


            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                NativeLibrary.SetDllImportResolver(typeof(SteamAPI).Assembly, 
                    ( name, assembly, path ) =>
                {
                    if (name == "steam_api")
                    {
                        return NativeLibrary.Load(
                            FolderInfo.CurrentNativeRoot.GetFilePath("libsteam_api.so")
                        );
                    }
                    return IntPtr.Zero;
                });
            }

            steamAPIInitHook = new(typeof(SteamAPI).GetMethod(nameof(SteamAPI.InitEx))!, Hook_SteamAPI_InitEx);
            steamAPIInitHook.Apply();

            if (SteamAPI.InitEx(out var err) != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            {
                Logger.Warning("Unable to initialize the Steam API: {reason}", err);
            }
        }

        private void Hook_Options_showMods( Hook_Options.orig_showMain orig, Options self )
        {
            orig(self);

            self.addSeparator("".AsHaxeString(), self.scrollerFlow);

            self.addToggleWidget("[DCCM] Core Modding - Enabled".AsHaxeString(), "".AsHaxeString(), () => true, Ref<bool>.In(true),
                self.scrollerFlow);
            foreach (var mod in EventSystem.FindReceivers<ModBase>())
            {
                self.addToggleWidget(mod.GetDisplayName().AsHaxeString(), "".AsHaxeString(), () => true, Ref<bool>.In(true),
                    self.scrollerFlow);
            }

        }

        private unsafe ArrayObj Hook_ModManager_getMods( Func<object, ArrayObj> orig, object self )
        {
            var result = orig(self);

            for (int i = 0; i < result.length; i++)
            {
                var mod = result.getDyn(i);
                var item = mod.item;
                var id = *(ulong*)(nint)item.id;
                if (id == MAPI_PFID)
                {
                    result.remove(mod);
                    break;
                }
            }

            return result;
        }
        private void Hook_SteamAchievementManager_unlock( HashlinkClosure orig, EAchievement arg1 )
        {
            return;
        }

        private bool Hook_SteamAchievementManager_isUnlocked( HashlinkClosure orig, EAchievement arg1 )
        {
            return false;
        }

        private void Hook__Api_sync( HashlinkClosure orig )
        {
            try
            {
                SteamAPI.RunCallbacks();
            }
            catch
            {
                // ignore
            }
        }

        void IOnGameExit.OnGameExit()
        {
            try
            {
                SteamAPI.Shutdown();
            }
            catch
            {
            }
        }
    }
}

using dc;
using dc.libs;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game;
using ModCore.Modules.Platforms;
using ModCore.Utilities;

namespace ModCore.Modules.Internals.Game
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    internal class GameBootModule : CoreModule<GameBootModule>,
        IOnAdvancedModuleInitializing
    {
        private static int updateCount;

        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            if (!OperatingSystem.IsAndroid())
            {
                Hook__Boot.main += Hook__Boot_main;
                Hook_Boot.init += Hook_Boot_init1;
                Hook_Boot.endInit += Hook_Boot_endInit1;
                Hook_Boot.update += Hook_Boot_update1;
            }
        }

        private void Hook__Boot_main( Hook__Boot.orig_main orig )
        {
            Logger.Information("Lifecycle GameBoot: Boot.main enter");
            if (GameInfo.GameVersion != GameInfo.DCCMVersion.Major)
            {
                Logger.Warning("The target game version for DCCM is {A}, not the {B}", GameInfo.DCCMVersion.Major,
                    GameInfo.GameVersion);
            }

            Logger.Information("Game version: v{ver} ({date}) - {hash} - {platform}",
                GameInfo.GameVersion,
                GameInfo.BuildDate,
                OperatingSystem.IsAndroid() ? "unknown" : GitVersion.Class.HASH.ToString(),
                GameInfo.Platform);

            if (GameInfo.Platform == GameInfo.PlatformKind.Steam)
            {
                try
                {
                    _ = new SteamPlatformModule();
                }
                catch (Exception ex)
                {
                    Logger.Warning(ex, "Failed to initialize SteamPlatformModule");
                }
            }

            EventSystem.BroadcastEvent<IOnBeforeGameInit>();
            orig();
            Logger.Information("Lifecycle GameBoot: Boot.main leave");
        }

        private void Hook_Boot_update1( Hook_Boot.orig_update orig, Boot self, double dt )
        {
            orig(self, dt);
            var count = Interlocked.Increment(ref updateCount);
            if (count <= 3 || count % 60 == 0)
            {
                Logger.Information("Lifecycle GameBoot: Boot.update #{Count} (dt={Dt:0.###})", count, dt);
            }
            EventSystem.BroadcastEvent<IOnFrameUpdate, double>(dt);
        }

        private void Hook_Boot_endInit1( Hook_Boot.orig_endInit orig, Boot self )
        {
            Logger.Information("Lifecycle GameBoot: Boot.endInit enter");
            orig(self);
            Logger.Information("Lifecycle GameBoot: Boot.endInit leave");
            EventSystem.BroadcastEvent<IOnGameEndInit>();
        }

        private void Hook_Boot_init1( Hook_Boot.orig_init orig, Boot self )
        {
            Logger.Information("Lifecycle GameBoot: Boot.init enter");
            orig(self);

            self.engine.window.window.set_title("Dead Cells with Core Modding".AsHaxeString());

            EventSystem.BroadcastEvent<IOnGameInit>();
            Logger.Information("Lifecycle GameBoot: Boot.init leave");
        }
    }
}

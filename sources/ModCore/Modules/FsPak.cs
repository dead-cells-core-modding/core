using dc;
using dc.hxd.fmt.pak;
using dc.libs.heaps.slib;
using Hashlink.Marshaling;
using Hashlink.Proxy.Clousre;
using Hashlink.Reflection.Types;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game;
using ModCore.Storage;
using ModCore.Utilities;
using System.Diagnostics;

namespace ModCore.Modules
{
    /// <summary>
    /// Provides access to the game's pak file system and resource loading hooks.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    public class FsPak : CoreModule<FsPak>,
        IOnBeforeGameInit,
        IOnGameInit
    {
        /// <inheritdoc/>
        public override int Priority => ModulePriorities.Game;
        /// <summary>
        /// Get the game's pak loader
        /// </summary>
        [Obsolete]
        public dc.hxd.fmt.pak.FileSystem? FileSystem { get; private set; } = null!;

        /// <summary>
        /// Gets the platform-specific pak file system instance.
        /// </summary>
        public dynamic FileSystemInterfact { get; private set; } = null!;

        /// <summary>
        /// Loads a pak file into the game's pak file system.
        /// </summary>
        /// <param name="path">The path of the pak file to load.</param>
        public void LoadPak(string path)
        {
            FileSystemInterfact.loadPak(path.AsHaxeString());
        }

        void IOnBeforeGameInit.OnBeforeGameInit()
        {
            (var reader, var fs) = GameInfo.IsMobile ?
                ("mobile.android.assets.Reader", "mobile.android.assets.FileSystem")
                : ("hxd.fmt.pak.Reader", "hxd.fmt.pak.FileSystem")
                ;

            HashlinkHooks.Instance.CreateHook(reader, "readHeader", Hook_Reader_readHeader1);

            if(GameInfo.IsMobile)
            {
                HashlinkHooks.Instance.CreateHook(fs, "addPak", Hook_FileSystem_addPak_mobile);
                HashlinkHooks.Instance.CreateHook(fs, "addRec", Hook_FileSystem_addRec_mobile);
            }
            else
            {
                HashlinkHooks.Instance.CreateHook(fs, "addPak", Hook_FileSystem_addPak_desktop);
                HashlinkHooks.Instance.CreateHook(fs, "addRec", Hook_FileSystem_addRec_desktop);
            }

            Hook__Assets.init += Hook__Assets_init;
            Hook__Boot.initRes += Hook__Boot_initRes;

            if (GameInfo.Platform == GameInfo.PlatformKind.Steam)
            {
                // Remove mod limit
                HashlinkHooks.Instance.CreateHook("hxd.fmt.pak.FileSystem", "loadModPak",
                    ( HashlinkClosure orig, dc.hxd.fmt.pak.FileSystem self, dc.String file ) =>
                    {
                        LoadPak(file.ToString());
                    }, true);
            }
        }
        private void Hook_FileSystem_addRec_mobile( HashlinkClosure orig, dc.hxd.fmt.pak.FileSystem self,
            dynamic parent, dc.String path, dc.hxd.fmt.pak.File f,
            dc.sys.io.FileInput pak, int delta)
        {
            orig.DynamicInvoke(self, parent, path, f, pak, delta);
            EventSystem.BroadcastEvent<IOnUpdatedPakRecord, string>(path.ToString());
        }

        private void Hook_FileSystem_addRec_desktop( HashlinkClosure orig, dc.hxd.fmt.pak.FileSystem self,
            dynamic parent, dc.String path, dc.hxd.fmt.pak.File f,
            dc.sys.io.FileInput pak, int delta, bool modPak )
        {
            orig.DynamicInvoke(self, parent, path, f, pak, delta, modPak);
            EventSystem.BroadcastEvent<IOnUpdatedPakRecord, string>(path.ToString());
        }

        private void Hook__Boot_initRes( Hook__Boot.orig_initRes orig )
        {
            orig();
            EventSystem.BroadcastEvent<IOnAfterLoadingAssets>();
        }

        private bool Hook__Assets_init( Hook__Assets.orig_init orig )
        {
            var result = orig();
            CDBManager.Instance.LoadJsonData(CDBManager.Instance.GetAlteredCDB());
            return result;
        }
        private void Hook_FileSystem_addPak_mobile( Action<dynamic, dynamic> orig,
            dynamic self, dynamic s )
        {
            if (FileSystemInterfact == null)
            {
                FileSystemInterfact = self;
#pragma warning disable CS0612
                FileSystem = self as dc.hxd.fmt.pak.FileSystem;
#pragma warning restore CS0612
            }
            orig(self, s);
        }
        private void Hook_FileSystem_addPak_desktop( Action<dynamic, dynamic, nint> orig,
            dynamic self, dynamic s, nint modPak )
        {
            if (FileSystemInterfact == null)
            {
                FileSystemInterfact = self;
#pragma warning disable CS0612
                FileSystem = self as dc.hxd.fmt.pak.FileSystem;
#pragma warning restore CS0612
            }
            orig(self, s, modPak);
        }

        private dynamic Hook_Reader_readHeader1( Func<dynamic, dynamic> orig, dynamic self )
        {
            ((HashlinkObjectType)HashlinkMarshal.Module.GetTypeByName("hxd.fmt.pak.FileSystem"))
                .GlobalValue.SetFieldValue("PAK_STAMP_HASH", null);

            var data = orig(self);
            data.stampHash = null;
            return data;
        }

        void IOnGameInit.OnGameInit()
        {
            LoadPak(FolderInfo.CoreRoot.GetFilePath("core/host/res.pak"));
        }
    }
}

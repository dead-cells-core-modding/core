using dc;
using dc.hxd.fmt.pak;
using Hashlink.Marshaling;
using Hashlink.Reflection.Types;
using ModCore.Abstractions;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game;
using ModCore.Storage;
using ModCore.Utilities;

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
            Logger.Information("FsPak: loading pak {Path}", path);
            Platform.PakUtils.LoadPak(path);
        }

        /// <summary>
        /// Records the pak file system instance when the game creates it.
        /// </summary>
        /// <param name="system">The pak file system object.</param>
        internal void InitializeFileSystem( object system )
        {
            if (FileSystemInterfact != null)
            {
                return;
            }

            FileSystemInterfact = system;
#pragma warning disable CS0612
            FileSystem = system as dc.hxd.fmt.pak.FileSystem;
#pragma warning restore CS0612
        }

        /// <summary>
        /// Clears the static stamp hash that the game writes into every pak header.
        /// </summary>
        internal static void ClearPakStampHash()
        {
            ((HashlinkObjectType)HashlinkMarshal.Module.GetTypeByName("hxd.fmt.pak.FileSystem"))
                .GlobalValue.SetFieldValue("PAK_STAMP_HASH", null);
        }

        /// <summary>
        /// Raises <see cref="IOnUpdatedPakRecord"/> for the specified record path.
        /// </summary>
        /// <param name="path">The path of the updated pak record.</param>
        internal static void NotifyPakRecordUpdated( dc.String path )
        {
            EventSystem.BroadcastEvent<IOnUpdatedPakRecord, string>(path.ToString());
        }

        void IOnBeforeGameInit.OnBeforeGameInit()
        {
            Platform.PakUtils.HookFsPak(this);

            Hook__Assets.init += Hook__Assets_init;
            Hook__Boot.initRes += Hook__Boot_initRes;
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

        void IOnGameInit.OnGameInit()
        {
            LoadPak(FolderInfo.CoreRoot.GetFilePath("core/host/res.pak"));
        }
    }
}

using ModCore.Abstractions;
using ModCore.Modules;
using ModCore.Utilities;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Implements the mobile pak file system hooks for the shared core.
    /// </summary>
    internal sealed class MobilePakUtils : IPakUtils
    {
        private FsPak? fsPak;
        private dc.mobile.android.assets.FileSystem? fileSystem;

        /// <inheritdoc/>
        public void HookFsPak( FsPak fsPak )
        {
            this.fsPak = fsPak;

            HashlinkHooks.Instance.CreateHook("mobile.android.assets.Reader", "readHeader", HookReadHeader);
            HashlinkHooks.Instance.CreateHook("mobile.android.assets.FileSystem", "addPak", HookAddPak);
            HashlinkHooks.Instance.CreateHook("mobile.android.assets.FileSystem", "addRec", HookAddRec);
        }

        /// <inheritdoc/>
        public void LoadPak( string path )
        {
            fileSystem!.loadPak(path.AsHaxeString());
        }

        private static dc.hxd.fmt.pak.Data HookReadHeader( dc.mobile.android.assets.Hook_Reader.orig_readHeader orig,
            dc.mobile.android.assets.Reader self )
        {
            FsPak.ClearPakStampHash();

            var data = orig(self);
            data.stampHash = null;
            return data;
        }

        private void HookAddPak( dc.mobile.android.assets.Hook_FileSystem.orig_addPak orig,
            dc.mobile.android.assets.FileSystem self, dc.mobile.android.assets.FileInput s )
        {
            fileSystem ??= self;
            fsPak!.InitializeFileSystem(self);
            orig(self, s);
        }

        private void HookAddRec( dc.mobile.android.assets.Hook_FileSystem.orig_addRec orig,
            dc.mobile.android.assets.FileSystem self, dc.mobile.android.assets._FileSystem.PakEntry parent,
            dc.String path, dc.hxd.fmt.pak.File f, dc.mobile.android.assets.FileInput pak, int delta )
        {
            orig(self, parent, path, f, pak, delta);
            FsPak.NotifyPakRecordUpdated(path);
        }
    }
}

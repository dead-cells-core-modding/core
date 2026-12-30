using Hashlink.Proxy.Clousre;
using ModCore.Abstractions;
using ModCore.Modules;
using ModCore.Utilities;

namespace ModCore.Desktop.Utils
{
    /// <summary>
    /// Implements the desktop pak file system hooks for the shared core.
    /// </summary>
    internal sealed class DesktopPakUtils : IPakUtils
    {
        private FsPak? fsPak;
        private dc.hxd.fmt.pak.FileSystem? fileSystem;

        /// <inheritdoc/>
        public void HookFsPak( FsPak fsPak )
        {
            this.fsPak = fsPak;

            HashlinkHooks.Instance.CreateHook("hxd.fmt.pak.Reader", "readHeader", HookReadHeader);
            HashlinkHooks.Instance.CreateHook("hxd.fmt.pak.FileSystem", "addPak", HookAddPak);
            HashlinkHooks.Instance.CreateHook("hxd.fmt.pak.FileSystem", "addRec", HookAddRec);

            if (GameInfo.Platform == GameInfo.PlatformKind.Steam)
            {
                // Remove mod limit
                HashlinkHooks.Instance.CreateHook("hxd.fmt.pak.FileSystem", "loadModPak", HookLoadModPak);
            }
        }

        /// <inheritdoc/>
        public void LoadPak( string path )
        {
            fileSystem!.loadPak(path.AsHaxeString());
        }

        private static dc.hxd.fmt.pak.Data HookReadHeader( dc.hxd.fmt.pak.Hook_Reader.orig_readHeader orig,
            dc.hxd.fmt.pak.Reader self )
        {
            FsPak.ClearPakStampHash();

            var data = orig(self);
            data.stampHash = null;
            return data;
        }

        private void HookAddPak( dc.hxd.fmt.pak.Hook_FileSystem.orig_addPak orig, dc.hxd.fmt.pak.FileSystem self,
            dc.sys.io.FileInput s, HaxeProxy.Runtime.Ref<bool> modPak )
        {
            fileSystem ??= self;
            fsPak!.InitializeFileSystem(self);
            orig(self, s, modPak);
        }

        private void HookAddRec( dc.hxd.fmt.pak.Hook_FileSystem.orig_addRec orig, dc.hxd.fmt.pak.FileSystem self,
            dc.hxd.fmt.pak.PakEntry parent, dc.String path, dc.hxd.fmt.pak.File f, dc.sys.io.FileInput pak, int delta,
            bool modPak )
        {
            orig(self, parent, path, f, pak, delta, modPak);
            FsPak.NotifyPakRecordUpdated(path);
        }

        private void HookLoadModPak( HashlinkClosure orig, dc.hxd.fmt.pak.FileSystem self, dc.String file )
        {
            LoadPak(file.ToString());
        }
    }
}

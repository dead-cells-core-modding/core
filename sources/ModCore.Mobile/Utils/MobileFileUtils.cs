using ModCore.Abstractions;
using dc.haxe.io;
using dc.tool;
using ModCore.Utilities;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Implements the mobile game file helpers for the shared core.
    /// </summary>
    internal sealed class MobileFileUtils : IFileUtils
    {
        /// <inheritdoc/>
        public Bytes GetFileBytes( _File file, string path, bool? local )
        {
            return file.getBytes(path.AsHaxeString(), local);
        }

        /// <inheritdoc/>
        public bool FileExists( _File file, string path, bool? local )
        {
            return file.exists(path.AsHaxeString(), local);
        }

        /// <inheritdoc/>
        public void DeleteFile( _File file, string path, bool? local )
        {
            file.delete(path.AsHaxeString(), local);
        }

        /// <inheritdoc/>
        public void SaveFileBytes( _File file, string path, Bytes bytes, bool? local )
        {
            file.saveBytes(path.AsHaxeString(), bytes, local);
        }
    }
}

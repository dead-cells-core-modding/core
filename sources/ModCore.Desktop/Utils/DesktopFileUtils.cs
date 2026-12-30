using ModCore.Abstractions;
using dc.haxe.io;
using dc.tool;
using ModCore.Utilities;

namespace ModCore.Desktop.Utils
{
    /// <summary>
    /// Implements the desktop game file helpers for the shared core.
    /// </summary>
    internal sealed class DesktopFileUtils : IFileUtils
    {
        /// <inheritdoc/>
        public Bytes GetFileBytes( _File file, string path, bool? local )
        {
            return file.getBytes(path.AsHaxeString());
        }

        /// <inheritdoc/>
        public bool FileExists( _File file, string path, bool? local )
        {
            return file.exists(path.AsHaxeString());
        }

        /// <inheritdoc/>
        public void DeleteFile( _File file, string path, bool? local )
        {
            file.delete(path.AsHaxeString());
        }

        /// <inheritdoc/>
        public void SaveFileBytes( _File file, string path, Bytes bytes, bool? local )
        {
            file.saveBytes(path.AsHaxeString(), bytes);
        }
    }
}

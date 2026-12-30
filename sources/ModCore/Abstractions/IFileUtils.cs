using dc.haxe.io;
using dc.tool;

namespace ModCore.Abstractions
{
    /// <summary>
    /// Exposes platform-specific implementations of the game's file helpers.
    /// </summary>
    public interface IFileUtils
    {
        /// <summary>
        /// Reads all bytes of a game file.
        /// </summary>
        /// <param name="file">The game file class.</param>
        /// <param name="path">The path of the file to read.</param>
        /// <param name="local">An optional flag passed to the mobile file implementation.</param>
        /// <returns>The bytes read from the file.</returns>
        Bytes GetFileBytes( _File file, string path, bool? local = null );

        /// <summary>
        /// Determines whether a game file exists.
        /// </summary>
        /// <param name="file">The game file class.</param>
        /// <param name="path">The path of the file to check.</param>
        /// <param name="local">An optional flag passed to the mobile file implementation.</param>
        /// <returns><see langword="true"/> if the file exists; otherwise, <see langword="false"/>.</returns>
        bool FileExists( _File file, string path, bool? local = null );

        /// <summary>
        /// Deletes a game file.
        /// </summary>
        /// <param name="file">The game file class.</param>
        /// <param name="path">The path of the file to delete.</param>
        /// <param name="local">An optional flag passed to the mobile file implementation.</param>
        void DeleteFile( _File file, string path, bool? local = null );

        /// <summary>
        /// Saves bytes to a game file.
        /// </summary>
        /// <param name="file">The game file class.</param>
        /// <param name="path">The path of the file to write.</param>
        /// <param name="bytes">The bytes to write.</param>
        /// <param name="local">An optional flag passed to the mobile file implementation.</param>
        void SaveFileBytes( _File file, string path, Bytes bytes, bool? local = null );
    }
}

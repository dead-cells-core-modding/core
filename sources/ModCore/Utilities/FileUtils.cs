using dc.haxe.io;
using dc.tool;
using System;
using System.Collections.Generic;
using System.Text;

namespace ModCore.Utilities
{
    /// <summary>
    /// Provides platform-aware file helpers for the game's file class.
    /// </summary>
    public static class FileUtils
    {
        extension( _File file )
        {
            /// <summary>
            /// Reads all bytes from a file.
            /// </summary>
            /// <param name="path">The path of the file to read.</param>
            /// <param name="local">An optional flag passed to the mobile file implementation.</param>
            /// <returns>The bytes read from the file.</returns>
            public Bytes GetBytes( string path, bool? local = null )
            {
                if(GameInfo.IsMobile)
                {
                    return ((dynamic)file).getBytes(path, local);
                }
                else
                {
                    return ((dynamic)file).getBytes(path);
                }
            }
            /// <summary>
            /// Determines whether a file exists.
            /// </summary>
            /// <param name="path">The path of the file to check.</param>
            /// <param name="local">An optional flag passed to the mobile file implementation.</param>
            /// <returns><see langword="true"/> if the file exists; otherwise, <see langword="false"/>.</returns>
            public bool Exists( string path, bool? local = null )
            {
                if (GameInfo.IsMobile)
                {
                    return ((dynamic)file).exists(path, local);
                }
                else
                {
                    return ((dynamic)file).exists(path);
                }
            }
            /// <summary>
            /// Deletes a file.
            /// </summary>
            /// <param name="path">The path of the file to delete.</param>
            /// <param name="local">An optional flag passed to the mobile file implementation.</param>
            /// <returns><see langword="true"/> if the file was deleted; otherwise, <see langword="false"/>.</returns>
            public bool Delete( string path, bool? local = null )
            {
                if (GameInfo.IsMobile)
                {
                    return ((dynamic)file).delete(path, local);
                }
                else
                {
                    return ((dynamic)file).delete(path);
                }
            }
            /// <summary>
            /// Writes bytes to a file.
            /// </summary>
            /// <param name="path">The path of the file to write.</param>
            /// <param name="bytes">The bytes to write.</param>
            /// <param name="local">An optional flag passed to the mobile file implementation.</param>
            public void SaveBytes( string path, Bytes bytes, bool? local = null )
            {
                if (GameInfo.IsMobile)
                {
                    ((dynamic)file).saveBytes(path, bytes, local);
                }
                else
                {
                    ((dynamic)file).saveBytes(path, bytes);
                }
            }
        }
    }
}

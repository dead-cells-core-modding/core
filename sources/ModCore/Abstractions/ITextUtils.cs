using dc.haxe.io;
using dc.libs.data;

namespace ModCore.Abstractions
{
    /// <summary>
    /// Exposes platform-specific text translation and language file decoding.
    /// </summary>
    public interface ITextUtils
    {
        /// <summary>
        /// Translates a text key with the game's language table.
        /// </summary>
        /// <param name="str">The text key.</param>
        /// <param name="dict">The optional formatting arguments.</param>
        /// <returns>The translated text.</returns>
        dc.String TranslateText( dc.String? str, object? dict );

        /// <summary>
        /// Decodes a string read from a .mo language file for the current platform.
        /// </summary>
        /// <param name="reader">The reader that produced the string.</param>
        /// <param name="str">The string read from the file.</param>
        /// <returns>The decoded string.</returns>
        dc.String DecodeMoString( MoReader reader, dc.String str );

        /// <summary>
        /// Reads a standard .mo language file into a key/value dictionary.
        /// </summary>
        /// <param name="data">The .mo file bytes.</param>
        /// <returns>The translation entries.</returns>
        Dictionary<string, string> ReadMo( Bytes data );
    }
}

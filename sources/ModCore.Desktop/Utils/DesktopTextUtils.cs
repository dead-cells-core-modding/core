using ModCore.Abstractions;
using ModCore.Utilities;
using dc.haxe.io;
using dc.libs.data;

namespace ModCore.Desktop.Utils
{
    /// <summary>
    /// Implements the desktop text translation and language file decoding for the shared core.
    /// </summary>
    internal sealed class DesktopTextUtils : ITextUtils
    {
        /// <inheritdoc/>
        public dc.String TranslateText( dc.String? str, object? dict )
        {
            return dc.Lang.Class.t.get(str, dict);
        }

        /// <inheritdoc/>
        public dc.String DecodeMoString( MoReader reader, dc.String str )
        {
            return str;
        }

        /// <inheritdoc/>
        public Dictionary<string, string> ReadMo( Bytes data )
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var reader = new MoReader(data);
            var texts = reader.parse();
            foreach (var key in texts.GetKeys())
            {
                var value = (dc.String)texts.get(key.AsHaxeString());
                result[key] = value.ToString() ?? "";
            }
            return result;
        }
    }
}

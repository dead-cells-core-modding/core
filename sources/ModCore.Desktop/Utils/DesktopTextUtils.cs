using ModCore.Abstractions;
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
    }
}

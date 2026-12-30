using ModCore.Abstractions;
using dc.haxe.io;
using dc.libs.data;
using ModCore.Utilities;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Implements the mobile text translation and language file decoding for the shared core.
    /// </summary>
    internal sealed class MobileTextUtils : ITextUtils
    {
        /// <inheritdoc/>
        public dc.String TranslateText( dc.String? str, object? dict )
        {
            return dc.Lang.Class.t.get(str, dict, str);
        }

        /// <inheritdoc/>
        public unsafe dc.String DecodeMoString( MoReader reader, dc.String str )
        {
            var buffer = Bytes.Class.alloc(str.length * 2);
            new ReadOnlySpan<byte>((void*)str.bytes, str.length * 2).CopyTo(buffer.AsSpan());
            reader.decrypt(buffer);
            return new string((char*)buffer.b).AsHaxeString();
        }
    }
}

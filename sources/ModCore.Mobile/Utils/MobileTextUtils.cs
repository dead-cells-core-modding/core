using ModCore.Abstractions;
using dc.haxe.io;
using dc.libs.data;
using ModCore.Utilities;
using System.Buffers.Binary;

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

        /// <inheritdoc/>
        public Dictionary<string, string> ReadMo( Bytes data )
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var span = data.AsMemory().Span;
            if (span.Length < 28 || BinaryPrimitives.ReadUInt32LittleEndian(span[..4]) != 0x950412de)
            {
                return result;
            }

            var count = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8, 4));
            var originalTable = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(12, 4));
            var translatedTable = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16, 4));
            for (var i = 0; i < count; i++)
            {
                var originalEntry = (int)originalTable + i * 8;
                var translatedEntry = (int)translatedTable + i * 8;
                if (originalEntry + 8 > span.Length || translatedEntry + 8 > span.Length)
                {
                    break;
                }

                var keyLength = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(originalEntry, 4));
                var keyOffset = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(originalEntry + 4, 4));
                var valueLength = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(translatedEntry, 4));
                var valueOffset = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(translatedEntry + 4, 4));
                if (keyOffset + keyLength > span.Length || valueOffset + valueLength > span.Length)
                {
                    continue;
                }

                var key = System.Text.Encoding.UTF8.GetString(span.Slice((int)keyOffset, (int)keyLength));
                if (key.Length == 0)
                {
                    continue;
                }

                result[key] = System.Text.Encoding.UTF8.GetString(span.Slice((int)valueOffset, (int)valueLength));
            }
            return result;
        }
    }
}

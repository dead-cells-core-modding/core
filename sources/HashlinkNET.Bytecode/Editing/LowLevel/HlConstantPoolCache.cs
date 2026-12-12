using System.Runtime.CompilerServices;
using System.Text;

namespace HashlinkNET.Bytecode.Editing.LowLevel;

/// <summary>
///     A lazily-built, per-<see cref="HlCode"/> cache of constant-pool indexes,
///     shared by all patchers that target the same bytecode file.
/// </summary>
internal sealed class HlConstantPoolCache
{
    private static readonly ConditionalWeakTable<HlCode, HlConstantPoolCache> caches = [];

    private readonly HlCode code;
    private Dictionary<int, int>? intIndexes;
    private Dictionary<double, int>? floatIndexes;
    private Dictionary<string, int>? stringIndexes;

    private HlConstantPoolCache( HlCode code )
    {
        this.code = code;
    }

    public static HlConstantPoolCache For( HlCode code )
    {
        return caches.GetValue(code, static c => new(c));
    }

    public int AddInt( int value )
    {
        if (intIndexes is null)
        {
            intIndexes = new(code.Ints.Count);
            for (var i = 0; i < code.Ints.Count; i++)
            {
                intIndexes.TryAdd(code.Ints[i], i);
            }
        }

        if (intIndexes.TryGetValue(value, out var index))
        {
            return index;
        }

        index = code.Ints.Count;
        code.Ints.Add(value);
        intIndexes[value] = index;
        return index;
    }

    public int AddFloat( double value )
    {
        if (floatIndexes is null)
        {
            floatIndexes = new(code.Floats.Count);
            for (var i = 0; i < code.Floats.Count; i++)
            {
                floatIndexes.TryAdd(code.Floats[i], i);
            }
        }

        if (floatIndexes.TryGetValue(value, out var index))
        {
            return index;
        }

        index = code.Floats.Count;
        code.Floats.Add(value);
        floatIndexes[value] = index;
        return index;
    }

    public int AddString( string value )
    {
        if (stringIndexes is null)
        {
            stringIndexes = new(code.Strings.Count, StringComparer.Ordinal);
            for (var i = 0; i < code.Strings.Count; i++)
            {
                stringIndexes.TryAdd(code.Strings[i], i);
            }
        }

        if (stringIndexes.TryGetValue(value, out var index))
        {
            return index;
        }

        index = code.Strings.Count;
        code.Strings.Add(value);
        code.StringLengths.Add(Encoding.UTF8.GetByteCount(value));
        stringIndexes[value] = index;
        return index;
    }
}

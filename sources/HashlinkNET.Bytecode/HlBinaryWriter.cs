using System.Buffers.Binary;
using System.Text;

namespace HashlinkNET.Bytecode;

/// <summary>
///     Serializes an <see cref="HlCode" /> back into the HashLink bytecode
///     (<c>HLB</c>) binary format. This is the inverse of
///     <see cref="HlBinaryReader" />.
/// </summary>
public sealed class HlBinaryWriter
{
    private readonly HlCode code;

    // A working copy of the string table. Strings referenced by the model but
    // not already present are appended here so their indexes stay stable for
    // the existing constants while the file is being built.
    private readonly List<string> strings;
    private readonly Dictionary<string, int> stringIndexes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> debugFileIndexes = new(StringComparer.Ordinal);

    /// <summary>
    ///     Creates a writer for the given <paramref name="code" />.
    /// </summary>
    /// <param name="code">The bytecode to serialize.</param>
    public HlBinaryWriter( HlCode code )
    {
        this.code = code;
        strings = new List<string>(code.Strings);

        for (var i = 0; i < strings.Count; i++)
        {
            stringIndexes.TryAdd(strings[i], i);
        }

        for (var i = 0; i < code.DebugFiles.Count; i++)
        {
            debugFileIndexes.TryAdd(code.DebugFiles[i], i);
        }
    }

    /// <summary>
    ///     Serializes the bytecode into a newly allocated byte array.
    /// </summary>
    /// <returns>The serialized <c>HLB</c> data.</returns>
    public byte[] ToBytes()
    {
        using var body = new MemoryStream();
        WriteBody(body);

        using var output = new MemoryStream();
        WriteHeader(output);

        body.Position = 0;
        body.CopyTo(output);

        var bytes = output.ToArray();

        if (code.Version >= 7)
        {
            // The file size is only known once everything has been written, so
            // back-patch the placeholder left in the header.
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4, 4), bytes.Length);
        }

        return bytes;
    }

    /// <summary>
    ///     Serializes the bytecode and writes it to <paramref name="stream" />.
    /// </summary>
    /// <param name="stream">The destination stream.</param>
    public void WriteTo( Stream stream )
    {
        var bytes = ToBytes();
        stream.Write(bytes, 0, bytes.Length);
    }

    private int GetOrAddString( string value )
    {
        if (stringIndexes.TryGetValue(value, out var index))
        {
            return index;
        }

        index = strings.Count;
        strings.Add(value);
        stringIndexes[value] = index;
        return index;
    }

    private void WriteBody( Stream stream )
    {
        if (code.Version >= 5)
        {
            WriteInt32(stream, code.Bytes.Count);
            foreach (var b in code.Bytes)
            {
                stream.WriteByte(b);
            }

            foreach (var position in code.BytePositions)
            {
                WriteUIndex(stream, position);
            }
        }

        if (code.HasDebug)
        {
            WriteUIndex(stream, code.DebugFiles.Count);
            WriteStringsBlock(stream, code.DebugFiles);
        }

        foreach (var type in code.Types)
        {
            WriteType(stream, type);
        }

        foreach (var global in code.Globals)
        {
            WriteIndex(stream, global.Value.TypeIndex);
        }

        foreach (var native in code.Natives)
        {
            WriteIndex(stream, GetOrAddString(native.Lib));
            WriteIndex(stream, GetOrAddString(native.Name));
            WriteIndex(stream, native.Type.Value.TypeIndex);
            WriteUIndex(stream, native.NativeIndex);
        }

        foreach (var function in code.Functions)
        {
            WriteFunction(stream, function);
        }

        if (code.Version >= 4)
        {
            foreach (var constant in code.Constants)
            {
                WriteUIndex(stream, constant.GlobalIndex);
                WriteUIndex(stream, constant.Fields.Length);
                foreach (var field in constant.Fields)
                {
                    WriteUIndex(stream, field);
                }
            }
        }
    }

    private void WriteHeader( Stream stream )
    {
        stream.Write("HLB"u8);
        stream.WriteByte((byte)code.Version);

        if (code.Version >= 7)
        {
            WriteInt32(stream, 0); // file size placeholder, patched in ToBytes

            Span<byte> buildId = stackalloc byte[16];
            buildId.Clear();
            var source = code.BuildId ?? [];
            source.AsSpan(0, Math.Min(source.Length, buildId.Length)).CopyTo(buildId);
            stream.Write(buildId);
        }

        WriteUIndex(stream, code.HasDebug ? 1 : 0);
        WriteUIndex(stream, code.Ints.Count);
        WriteUIndex(stream, code.Floats.Count);
        WriteUIndex(stream, strings.Count);
        if (code.Version >= 5)
        {
            WriteUIndex(stream, code.BytePositions.Count);
        }

        WriteUIndex(stream, code.Types.Count);
        WriteUIndex(stream, code.Globals.Count);
        WriteUIndex(stream, code.Natives.Count);
        WriteUIndex(stream, code.Functions.Count);
        if (code.Version >= 4)
        {
            WriteUIndex(stream, code.Constants.Count);
        }

        WriteUIndex(stream, code.Entrypoint);

        foreach (var value in code.Ints)
        {
            WriteInt32(stream, value);
        }

        foreach (var value in code.Floats)
        {
            WriteDouble(stream, value);
        }

        WriteStringsBlock(stream, strings);
    }

    private void WriteType( Stream stream, HlType type )
    {
        stream.WriteByte((byte)type.Kind);

        switch (type.Kind)
        {
            case HlTypeKind.Fun:
            case HlTypeKind.Method:
                {
                    var fun = ((HlTypeWithFun)type).FunctionDescription;
                    stream.WriteByte((byte)fun.Arguments.Length);
                    foreach (var argument in fun.Arguments)
                    {
                        WriteIndex(stream, argument.Value.TypeIndex);
                    }

                    WriteIndex(stream, fun.ReturnType.Value.TypeIndex);
                }
                break;

            case HlTypeKind.Obj:
            case HlTypeKind.Struct:
                {
                    var obj = ((HlTypeWithObj)type).Obj;
                    WriteUString(stream, obj.Name);
                    WriteIndex(stream, obj.Super?.Value.TypeIndex ?? -1);
                    WriteUIndex(stream, obj.GlobalValue);
                    WriteUIndex(stream, obj.Fields.Length);
                    WriteUIndex(stream, obj.Protos.Length);
                    WriteUIndex(stream, obj.Bindings.Length);

                    foreach (var field in obj.Fields)
                    {
                        WriteUString(stream, field.Name);
                        WriteIndex(stream, field.Type.Value.TypeIndex);
                    }

                    foreach (var proto in obj.Protos)
                    {
                        WriteUString(stream, proto.Name);
                        WriteUIndex(stream, proto.FIndex);
                        WriteIndex(stream, proto.PIndex);
                    }

                    foreach (var binding in obj.Bindings)
                    {
                        WriteUIndex(stream, binding.FieldIndex);
                        WriteUIndex(stream, binding.FunctionIndex);
                    }
                }
                break;

            case HlTypeKind.Ref:
            case HlTypeKind.Null:
            case HlTypeKind.Packed:
                {
                    WriteIndex(stream, ((HlTypeWithType)type).Type.Value.TypeIndex);
                }
                break;

            case HlTypeKind.Virtual:
                {
                    var @virtual = ((HlTypeWithVirtual)type).Virtual;
                    WriteUIndex(stream, @virtual.Fields.Length);
                    foreach (var field in @virtual.Fields)
                    {
                        WriteUString(stream, field.Name);
                        WriteIndex(stream, field.Type.Value.TypeIndex);
                    }
                }
                break;

            case HlTypeKind.Abstract:
                {
                    WriteUString(stream, ((HlTypeWithAbsName)type).AbstractName);
                }
                break;

            case HlTypeKind.Enum:
                {
                    var @enum = ((HlTypeWithEnum)type).Enum;
                    WriteUString(stream, @enum.Name);
                    WriteUIndex(stream, @enum.GlobalValue);
                    WriteUIndex(stream, @enum.Constructs.Length);

                    foreach (var construct in @enum.Constructs)
                    {
                        WriteUString(stream, construct.Name);
                        WriteUIndex(stream, construct.Params.Length);
                        foreach (var @param in construct.Params)
                        {
                            WriteIndex(stream, @param.Value.TypeIndex);
                        }

                        if (code.Version >= 7 && construct.Params.Length > 0)
                        {
                            for (var i = 0; i < construct.Params.Length; i++)
                            {
                                var name = i < construct.ParameterNames.Length
                                    ? construct.ParameterNames[i]
                                    : null;
                                WriteUIndex(stream, name is null ? 0 : GetOrAddString(name) + 1);
                            }
                        }
                    }
                }
                break;

            default:
                // Primitive kinds (Void, UI8, ... Guid) only carry their kind byte.
                break;
        }
    }

    private void WriteFunction( Stream stream, HlFunction function )
    {
        WriteIndex(stream, function.Type.Value.TypeIndex);
        WriteUIndex(stream, function.FunctionIndex);
        WriteUIndex(stream, function.LocalVariables.Length);
        WriteUIndex(stream, function.Opcodes.Length);

        foreach (var local in function.LocalVariables)
        {
            WriteIndex(stream, local.Value.TypeIndex);
        }

        foreach (var opcode in function.Opcodes)
        {
            WriteOpcode(stream, opcode);
        }

        if (code.Version >= 7)
        {
            WriteUIndex(stream, function.Name is null ? 0 : GetOrAddString(function.Name) + 1);
        }

        if (!code.HasDebug)
        {
            return;
        }

        WriteDebugInfos(stream, function);

        if (code.Version < 3)
        {
            return;
        }

        var assigns = function.Assigns ?? [];
        WriteUIndex(stream, assigns.Length);
        foreach (var assign in assigns)
        {
            WriteUIndex(stream, GetOrAddString(assign.Name ?? string.Empty));
            WriteIndex(stream, assign.Index);
            if (code.Version >= 6)
            {
                WriteIndex(stream, assign.ScopeEnd + 1);
            }
        }
    }

    private static void WriteOpcode( Stream stream, HlOpcode opcode )
    {
        var data = opcode.Data;
        var kind = opcode.Kind;

        // The native loader reads the opcode kind as a single byte.
        stream.WriteByte((byte)kind);

        switch (kind)
        {
            case HlOpcodeKind.CallN:
            case HlOpcodeKind.CallClosure:
            case HlOpcodeKind.CallMethod:
            case HlOpcodeKind.CallThis:
            case HlOpcodeKind.MakeEnum:
                {
                    var count = data[3];
                    WriteIndex(stream, data[1]);
                    WriteIndex(stream, data[2]);
                    stream.WriteByte((byte)count);
                    for (var i = 0; i < count; i++)
                    {
                        WriteIndex(stream, data[4 + i]);
                    }
                }
                break;

            case HlOpcodeKind.Switch:
                {
                    // The length is stored before the extra parameters in the
                    // model but read after them from the stream, so reorder.
                    var count = data[2];
                    WriteUIndex(stream, data[1]);
                    WriteUIndex(stream, data[2]);
                    for (var i = 0; i < count; i++)
                    {
                        WriteUIndex(stream, data[4 + i]);
                    }

                    WriteUIndex(stream, data[3]);
                }
                break;

            default:
                {
                    for (var i = 1; i < data.Length; i++)
                    {
                        WriteIndex(stream, data[i]);
                    }
                }
                break;
        }
    }

    private void WriteDebugInfos( Stream stream, HlFunction function )
    {
        var debug = function.Debug;
        if (debug is null)
        {
            throw new InvalidOperationException(
                $"Function '{function.Name ?? function.FunctionIndex.ToString()}' has no debug info " +
                "although the code is marked as having debug information.");
        }

        if (code.DebugFiles.Count == 0)
        {
            throw new InvalidOperationException(
                "The code is marked as having debug information but no debug files are present.");
        }

        var fileIndexes = new int[debug.Length];
        for (var i = 0; i < debug.Length; i++)
        {
            var fileName = debug[i].FileName;
            if (fileName is null || !debugFileIndexes.TryGetValue(fileName, out fileIndexes[i]))
            {
                throw new InvalidOperationException(
                    $"Debug info references file '{fileName}' which is not in DebugFiles.");
            }
        }

        var currentFile = -1;
        var currentLine = 0;
        var index = 0;

        while (index < debug.Length)
        {
            var file = fileIndexes[index];
            if (file != currentFile)
            {
                // File change: the low bit flags it; the rest of the first byte
                // and the following byte encode the file index.
                stream.WriteByte((byte)(((file >> 8) << 1) | 1));
                stream.WriteByte((byte)(file & 0xFF));
                currentFile = file;
            }

            var line = debug[index].Line;

            // Length of the run of instructions that share this file and line.
            var runEnd = index + 1;
            while (runEnd < debug.Length && fileIndexes[runEnd] == file && debug[runEnd].Line == line)
            {
                runEnd++;
            }

            var run = runEnd - index;

            if (line != currentLine)
            {
                var delta = line - currentLine;
                if (delta is > 0 and <= 31)
                {
                    // Advance form: emits a single instruction and moves the line.
                    stream.WriteByte((byte)((delta << 3) | 4));
                }
                else
                {
                    // Absolute form: 21-bit line, low three bits of the first
                    // byte must be zero.
                    stream.WriteByte((byte)((line & 0x1F) << 3));
                    stream.WriteByte((byte)((line >> 5) & 0xFF));
                    stream.WriteByte((byte)((line >> 13) & 0xFF));
                }

                currentLine = line;
                index++;
                run--;
            }

            // Emit the rest of the run with the repeat form (delta 0).
            while (run > 0)
            {
                var chunk = Math.Min(run, 15);
                stream.WriteByte((byte)((chunk << 2) | 2));
                run -= chunk;
                index += chunk;
            }
        }
    }

    private static void WriteStringsBlock( Stream stream, IReadOnlyList<string> values )
    {
        // The stored lengths (HlCode.StringLengths / DebugFileLengths) are fully
        // determined by the strings themselves, so they are recomputed here
        // instead of trusting the cached copies.
        var encoded = new byte[values.Count][];
        var size = 0;
        for (var i = 0; i < values.Count; i++)
        {
            encoded[i] = Encoding.UTF8.GetBytes(values[i]);
            size += encoded[i].Length + 1;
        }

        WriteInt32(stream, size);
        foreach (var data in encoded)
        {
            stream.Write(data);
            stream.WriteByte(0);
        }

        foreach (var data in encoded)
        {
            WriteUIndex(stream, data.Length);
        }
    }

    private static void WriteInt32( Stream stream, int value )
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
        stream.Write(buffer);
    }

    private static void WriteDouble( Stream stream, double value )
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(buffer, value);
        stream.Write(buffer);
    }

    internal static void WriteIndex( Stream stream, int value )
    {
        if (value >= 0 && value < 0x80)
        {
            stream.WriteByte((byte)value);
            return;
        }

        var sign = 0;
        long magnitude = value;
        if (value < 0)
        {
            sign = 0x20;
            magnitude = -(long)value;
        }

        if (magnitude <= 0x1FFF)
        {
            var m = (int)magnitude;
            stream.WriteByte((byte)(0x80 | sign | ((m >> 8) & 0x1F)));
            stream.WriteByte((byte)(m & 0xFF));
        }
        else if (magnitude <= 0x1FFFFFFF)
        {
            var m = (int)magnitude;
            stream.WriteByte((byte)(0x80 | 0x40 | sign | ((m >> 24) & 0x1F)));
            stream.WriteByte((byte)((m >> 16) & 0xFF));
            stream.WriteByte((byte)((m >> 8) & 0xFF));
            stream.WriteByte((byte)(m & 0xFF));
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Index value is too large to encode.");
        }
    }

    internal static void WriteUIndex( Stream stream, int value )
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Unsigned index cannot be negative.");
        }

        WriteIndex(stream, value);
    }

    private void WriteUString( Stream stream, string value )
    {
        WriteIndex(stream, GetOrAddString(value));
    }
}

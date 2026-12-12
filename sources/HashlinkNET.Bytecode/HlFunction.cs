using System.Buffers.Binary;
using System.Security.Cryptography;

namespace HashlinkNET.Bytecode;

/// <summary>
///     A HashLink function.
/// </summary>
public class HlFunction
{
    /// <summary>
    ///     The index of the function in the HashLink binary.
    /// </summary>
    public int FunctionIndex { get; set; }

    /// <summary>
    ///     The name of the function, if present. Only available in bytecode
    ///     version 7 and later.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    ///     A reference to the type definition which describes this function.
    /// </summary>
    public HlTypeRef Type { get; set; }

    /// <summary>
    ///     The local variables (registers) of the function.
    /// </summary>
    public HlTypeRef[] LocalVariables { get; set; }

    /// <summary>
    ///     The opcodes of the function.
    /// </summary>
    public HlOpcode[] Opcodes { get; set; }

    /// <summary>
    ///     Debug information for the function. The file and line information
    ///     for each instruction.
    /// </summary>
    public HlFunDebug[]? Debug { get; set; }

    public HlFunAssign[]? Assigns { get; set; }

    public HlFunction( int functionIndex, HlTypeRef type, HlTypeRef[] localVariables, HlOpcode[] opcodes, string? name = null )
    {
        FunctionIndex = functionIndex;
        Type = type;
        LocalVariables = localVariables;
        Opcodes = opcodes;
        Name = name;
    }

    /// <summary>
    ///     Computes a SHA-256 hash over the function's opcode count, opcode data
    ///     and local variable list. The result is Base64 encoded and can be used
    ///     to detect whether the bytecode backing a generated pseudocode method
    ///     has changed since it was generated.
    /// </summary>
    /// <returns>The Base64 encoded SHA-256 hash of the function's opcodes and variables.</returns>
    public string ComputeOpcodesHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        AppendInt(hash, Opcodes.Length);
        foreach (var opcode in Opcodes)
        {
            foreach (var value in opcode.Data)
            {
                AppendInt(hash, value);
            }
        }

        AppendInt(hash, LocalVariables.Length);
        foreach (var variable in LocalVariables)
        {
            AppendInt(hash, variable.Value.TypeIndex);
        }

        return Convert.ToBase64String(hash.GetHashAndReset());
    }

    private static void AppendInt( IncrementalHash hash, int value )
    {
        Span<byte> buffer = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
        hash.AppendData(buffer);
    }
}

/// <summary>
///     An assign which makes up a HashLink function.
/// </summary>
public struct HlFunDebug
{
    public string? FileName { get; set; }
    public int Line { get; set; }
    public HlFunDebug( string? filename, int line )
    {
        FileName = filename;
        Line = line;
    }

    public override string ToString()
    {
        return $"{FileName}:{Line}";
    }
}

/// <summary>
///     An assign which makes up a HashLink function.
/// </summary>
public struct HlFunAssign
{
    public string? Name { get; set; }
    public int Index { get; set; }

    /// <summary>
    ///     The position at which the assigned variable goes out of scope, or
    ///     <c>-1</c> when no scope end is recorded. Only available in bytecode
    ///     version 6 and later.
    /// </summary>
    public int ScopeEnd { get; set; }

    public HlFunAssign( string? name, int index, int scopeEnd = -1 )
    {
        Name = name;
        Index = index;
        ScopeEnd = scopeEnd;
    }

    public override string ToString()
    {
        return $"{Index}: {Name}";
    }
}

/// <summary>
///     An opcode which makes up a HashLink function.
/// </summary>
public readonly struct HlOpcode
{
    public class OpcodeContext
    {
        public int[] Data { get; set; } = [];
    }
    /// <summary>
    ///     The kind of opcode.
    /// </summary>
    public readonly HlOpcodeKind Kind => (HlOpcodeKind)Data[0];

    /// <summary>
    ///     The parameters of the opcode.
    /// </summary>
    public readonly ReadOnlySpan<int> Parameters => Data[1..];
    public readonly OpcodeContext Context => ctx;
    public readonly ReadOnlySpan<int> Data => new(ctx.Data, start, length);

    private readonly int start;
    private readonly int length;

    private readonly OpcodeContext ctx;

    public HlOpcode( int start, int length, OpcodeContext ctx )
    {
        this.start = start;
        this.length = length;
        this.ctx = ctx;
    }

    public HlOpcode( params int[] data ) : this(0, data.Length, new OpcodeContext
    {
        Data = data
    })
    {
        
    }

    public HlOpcode(HlOpcodeKind kind, params ReadOnlySpan<int> param) : this((int[])[(int)kind, ..param])
    {

    }

    public readonly override string ToString()
    {
        return Kind.ToString();
    }
}

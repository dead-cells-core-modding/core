using HashlinkNET.Bytecode;

namespace HashlinkNET.Dehlc;

/// <summary>
/// A Hashlink native function recovered from an HL/C image.
/// </summary>
public sealed class HlcNativeFunctionInfo
{
    /// <summary>Gets the native library name (for example <c>std</c>).</summary>
    public required string Lib { get; init; }
    /// <summary>Gets the native function name within the library.</summary>
    public required string Name { get; init; }
    /// <summary>Gets the Hashlink function index.</summary>
    public int FunctionIndex { get; init; }
    /// <summary>Gets the Hashlink type index of the function signature.</summary>
    public int TypeIndex { get; init; }
    /// <summary>Gets the virtual relative address of the native function.</summary>
    public ulong Address { get; init; }
}

/// <summary>
/// Native layout information recovered from an HL/C image. All addresses are virtual
/// relative addresses: add the module load base to reach the in-memory object.
/// </summary>
public sealed class HlcGameCodeLayout
{
    /// <summary>Gets the recovered metadata-only bytecode.</summary>
    public required HlCode Code { get; init; }
    /// <summary>
    /// Gets the GOT slot address of each type, indexed by the type index of
    /// <see cref="Code"/>. A zero entry means the type has no GOT slot.
    /// </summary>
    public required IReadOnlyList<ulong> TypeGOTSlots { get; init; }
    /// <summary>
    /// Gets the GLOB_DAT GOT slots for HLC global variables, in the extracted global order.
    /// </summary>
    public required IReadOnlyList<ulong> GlobalGOTSlots { get; init; }
    /// <summary>
    /// Gets the virtual addresses of the original HLC global slots corresponding to
    /// <see cref="GlobalGOTSlots"/>.
    /// </summary>
    public required IReadOnlyList<ulong> GlobalAddresses { get; init; }
    public required IReadOnlyList<ulong> GlobalAbsAddresses { get; init; }
    public required IReadOnlyList<ulong> GlobalAbsSlots { get; init; }
    /// <summary>
    /// Gets the target virtual relative address of each function pointer in
    /// <c>hl_functions_ptrs</c>, indexed by the Hashlink function index.
    /// </summary>
    public required IReadOnlyList<ulong> FunctionPtrs { get; init; }
    /// <summary>Gets the Hashlink internal (native) functions.</summary>
    public required IReadOnlyList<HlcNativeFunctionInfo> NativeFunctions { get; init; }
}

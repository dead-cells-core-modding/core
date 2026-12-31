using HashlinkNET.Bytecode;

namespace HashlinkNET.Dehlc;

/// <summary>Options for <see cref="HlcMetadataExtractor"/>.</summary>
public sealed class HlcExtractionOptions
{
    /// <summary>
    /// Renames anonymous arrow-function context enums to <c>UnnamedEnum&lt;index&gt;</c>.
    /// This works around the current GameProxy compiler requiring closure usage data
    /// (which metadata-only bytecode cannot carry) when it recognises such an enum.
    /// Leave false to keep the faithful recovered names.
    /// </summary>
    public bool NormalizeAnonymousEnums { get; set; }
}

/// <summary>
/// Recovers a metadata-only Hashlink bytecode image from the AArch64 shared library
/// produced by HL/C (hlc). The returned <see cref="HlCode"/> contains the full type
/// graph, function and native tables and the global table; every non-native function
/// carries the argument registers, a return register typed like the function's return
/// type, and a single <c>Ret</c> of that return register instead of its original body.
/// Extraction is pure managed code and needs no native disassembler library.
/// </summary>
public static class HlcMetadataExtractor
{
    /// <summary>Extracts metadata from an AArch64 ELF shared library file.</summary>
    /// <param name="binaryPath">Path to the HL/C output (for Android, <c>libnative-lib.so</c>).</param>
    /// <param name="options">Optional extraction options.</param>
    /// <param name="progress">Optional callback receiving short progress messages.</param>
    /// <returns>The recovered metadata as an <see cref="HlCode"/>.</returns>
    /// <exception cref="InvalidDataException">The input is not a supported ELF image or lacks the Hashlink tables.</exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    public static HlCode Extract(string binaryPath, HlcExtractionOptions? options = null,
        Action<string>? progress = null)
        => ExtractCore(HlcExtractor.Extract(File.ReadAllBytes(binaryPath), progress), options);

    /// <summary>Extracts metadata from an in-memory AArch64 ELF shared library.</summary>
    /// <param name="data">The raw ELF image bytes.</param>
    /// <param name="options">Optional extraction options.</param>
    /// <param name="progress">Optional callback receiving short progress messages.</param>
    /// <returns>The recovered metadata as an <see cref="HlCode"/>.</returns>
    /// <exception cref="InvalidDataException">The input is not a supported ELF image or lacks the Hashlink tables.</exception>
    public static HlCode Extract(byte[] data, HlcExtractionOptions? options = null,
        Action<string>? progress = null)
        => ExtractCore(HlcExtractor.Extract(data, progress), options);

    /// <summary>Extracts metadata from an AArch64 ELF file and serializes it as a metadata-only HLB (v4) file.</summary>
    /// <param name="binaryPath">Path to the HL/C output.</param>
    /// <param name="options">Optional extraction options.</param>
    /// <param name="progress">Optional callback receiving short progress messages.</param>
    /// <returns>The serialized HLB bytes.</returns>
    public static byte[] ExtractHlboot(string binaryPath, HlcExtractionOptions? options = null,
        Action<string>? progress = null)
        => Extract(binaryPath, options, progress).ToBytes();

    /// <summary>Extracts metadata from an in-memory AArch64 ELF image and serializes it as a metadata-only HLB (v4) file.</summary>
    /// <param name="data">The raw ELF image bytes.</param>
    /// <param name="options">Optional extraction options.</param>
    /// <param name="progress">Optional callback receiving short progress messages.</param>
    /// <returns>The serialized HLB bytes.</returns>
    public static byte[] ExtractHlboot(byte[] data, HlcExtractionOptions? options = null,
        Action<string>? progress = null)
        => Extract(data, options, progress).ToBytes();

    /// <summary>Extracts bytecode together with its native table layout from an AArch64 ELF file.</summary>
    /// <param name="binaryPath">Path to the HL/C output.</param>
    /// <param name="options">Optional extraction options.</param>
    /// <param name="progress">Optional callback receiving short progress messages.</param>
    /// <returns>The recovered bytecode and native table addresses.</returns>
    public static HlcGameCodeLayout ExtractLayout(string binaryPath, HlcExtractionOptions? options = null,
        Action<string>? progress = null)
        => ExtractLayoutCore(HlcExtractor.Extract(File.ReadAllBytes(binaryPath), progress), options);

    /// <summary>Extracts bytecode together with its native table layout from an in-memory ELF image.</summary>
    /// <param name="data">The raw ELF image bytes.</param>
    /// <param name="options">Optional extraction options.</param>
    /// <param name="progress">Optional callback receiving short progress messages.</param>
    /// <returns>The recovered bytecode and native table addresses.</returns>
    public static HlcGameCodeLayout ExtractLayout(byte[] data, HlcExtractionOptions? options = null,
        Action<string>? progress = null)
        => ExtractLayoutCore(HlcExtractor.Extract(data, progress), options);

    private static HlCode ExtractCore(HlcMetadata metadata, HlcExtractionOptions? options)
    {
        if (options?.NormalizeAnonymousEnums == true)
        {
            metadata.NormalizeAnonymousEnums();
        }

        return metadata.ToHlCode();
    }

    private static HlcGameCodeLayout ExtractLayoutCore(HlcMetadata metadata, HlcExtractionOptions? options)
    {
        if (options?.NormalizeAnonymousEnums == true)
        {
            metadata.NormalizeAnonymousEnums();
        }

        var code = metadata.ToHlCode(out var typeIdMap);
        var typeGOTSlots = new ulong[code.Types.Count];
        for (var i = 0; i < typeIdMap.Length; i++)
        {
            var typeIndex = typeIdMap[i];
            if (typeIndex >= 0 && typeGOTSlots[typeIndex] == 0)
            {
                typeGOTSlots[typeIndex] = metadata.TypeGOTSlots[i];
            }
        }

        var nativeFunctions = metadata.Natives.Select(n => new HlcNativeFunctionInfo
        {
            Lib = n.Lib,
            Name = n.Name,
            FunctionIndex = n.FIndex,
            TypeIndex = n.Type >= 0 ? typeIdMap[n.Type] : -1,
            Address = metadata.FunctionPtrs[n.FIndex],
        }).ToArray();

        return new HlcGameCodeLayout
        {
            Code = code,
            TypeGOTSlots = typeGOTSlots,
            GlobalGOTSlots = metadata.GlobalGOTSlots,
            GlobalAddresses = metadata.GlobalAddresses,
            GlobalAbsAddresses = metadata.GlobalAbsAddresses,
            GlobalAbsSlots = metadata.GlobalAbsSlots,
            FunctionPtrs = metadata.FunctionPtrs,
            NativeFunctions = nativeFunctions,
        };
    }
}

using LibObjectFile.Elf;

namespace HashlinkNET.Dehlc;

internal sealed partial class HlcExtractorSession
{
    private readonly byte[] _data;
    private readonly ElfSegment[] _segments;
    private readonly ElfSymbol[] _symbols;
    private readonly Dictionary<ulong, (uint Type, uint SymbolIndex, long Addend)> _relocations;
    private readonly ulong _textAddress;
    private readonly ulong _textSize;
    private readonly Action<string>? _log;
    private readonly Dictionary<string, ElfSymbol> _byName;
    private readonly Dictionary<ulong, string> _typeSymbols = new();
    private readonly Dictionary<ulong, (int Reg, long Disp, ulong Back)> _stubs = new();
    private readonly Dictionary<ulong, string?> _pltCache = new();
    private readonly Dictionary<ulong, ulong> _init = new();
    private readonly List<(ulong Payload, ulong GlobalAddr, string? GlobalSym)> _globalLinks = new();
    private readonly List<ulong> _globalAddresses = new();
    private readonly List<HlcTypeInfo> _types = new();
    private readonly List<ulong> _functionPtrs = new();
    private readonly List<ulong> _typeAddrs = new();
    private readonly List<bool> _typeDecoded = new();
    private readonly Dictionary<ulong, int> _addrToIdx = new();
    private int _badRefCount;
    private readonly Dictionary<string, int> _typeByName = new(StringComparer.Ordinal);

    public HlcExtractorSession(byte[] data, ElfFile elf, Action<string>? log)
    {
        _data = data;
        _log = log;
        _segments = elf.Segments.Where(s => s.Type == ElfSegmentTypeCore.Load).ToArray();
        _symbols = elf.Sections.OfType<ElfSymbolTable>()
            .FirstOrDefault(s => s.Type == ElfSectionType.DynamicLinkerSymbolTable)?
            .Entries.ToArray() ?? [];
        _relocations = ReadRelocations(elf);
        var textSection = elf.Sections.FirstOrDefault(s => s.Name.Value == ".text");
        if (textSection != null)
        {
            _textAddress = textSection.VirtualAddress;
            _textSize = textSection.Size;
        }

        _byName = new Dictionary<string, ElfSymbol>(StringComparer.Ordinal);
        foreach (var s in _symbols)
        {
            if (!s.SectionLink.IsEmpty && s.Value != 0)
            {
                _byName.TryAdd(s.Name.Value, s);
            }

            if (!s.SectionLink.IsEmpty && s.Value != 0 && s.Size >= 32 &&
                (s.Name.Value.StartsWith("t$", StringComparison.Ordinal) || s.Name.Value.StartsWith("hlt_", StringComparison.Ordinal)))
            {
                _typeSymbols[s.Value] = s.Name.Value;
            }
        }
    }

    public HlcMetadata Run()
    {
        ScanTailStubs();
        DecodeWiring("hl_init_types");
        DecodeWiring("fun$init");
        BuildInitialTypeList();
        DecodePendingTypes();
        var functions = DecodeFunctions();
        DecodePendingTypes();
        var natives = ClassifyNatives(functions);
        var globals = DecodeGlobals();
        var typeGOTSlots = ResolveTypeGOTSlots();
        var globalGOTSlots = ResolveGlobalGOTSlots();
        var globalAbsRelocations = ResolveGlobalAbsRelocations();
        var globalAbsAddresses = globalAbsRelocations.Select(x => x.GlobalAddress).ToList();
        var globalAbsSlots = globalAbsRelocations.Select(x => x.Slot).ToList();

        Log($"types: {_types.Count}, functions: {functions.Count}, natives: {natives.Count}, globals: {globals.Count}, bad refs: {_badRefCount}");
        return new HlcMetadata
        {
            Types = _types,
            Functions = functions,
            Natives = natives,
            Globals = globals,
            TypeGOTSlots = typeGOTSlots,
            FunctionPtrs = [.. _functionPtrs],
            GlobalGOTSlots = globalGOTSlots,
            GlobalAddresses = [.. _globalAddresses],
            GlobalAbsAddresses = globalAbsAddresses,
            GlobalAbsSlots = globalAbsSlots,
        };
    }
}

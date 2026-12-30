using ELFSharp.ELF;
using ELFSharp.ELF.Sections;
using ELFSharp.ELF.Segments;

namespace HashlinkNET.Dehlc;

internal sealed partial class HlcExtractorSession
{
    private readonly byte[] _data;
    private readonly Segment<ulong>[] _segments;
    private readonly SymbolEntry<ulong>[] _symbols;
    private readonly Dictionary<ulong, (uint Type, uint SymbolIndex, long Addend)> _relocations;
    private readonly ulong _textAddress;
    private readonly ulong _textSize;
    private readonly Action<string>? _log;
    private readonly Dictionary<string, SymbolEntry<ulong>> _byName;
    private readonly Dictionary<ulong, string> _typeSymbols = new();
    private readonly Dictionary<ulong, (int Reg, long Disp, ulong Back)> _stubs = new();
    private readonly Dictionary<ulong, string?> _pltCache = new();
    private readonly Dictionary<ulong, ulong> _init = new();
    private readonly List<(ulong Payload, ulong GlobalAddr, string? GlobalSym)> _globalLinks = new();
    private readonly List<HlcTypeInfo> _types = new();
    private readonly List<ulong> _typeAddrs = new();
    private readonly List<bool> _typeDecoded = new();
    private readonly Dictionary<ulong, int> _addrToIdx = new();
    private int _badRefCount;
    private readonly Dictionary<string, int> _typeByName = new(StringComparer.Ordinal);

    public HlcExtractorSession(byte[] data, ELF<ulong> elf, Action<string>? log)
    {
        _data = data;
        _log = log;
        _segments = elf.Segments.Where(s => s.Type == SegmentType.Load).ToArray();
        _symbols = elf.GetSections<SymbolTable<ulong>>()
            .FirstOrDefault(s => s.Type == SectionType.DynamicSymbolTable)?
            .Entries.ToArray() ?? [];
        _relocations = ReadRelocations(elf);
        if (elf.TryGetSection(".text", out var textSection))
        {
            _textAddress = textSection.LoadAddress;
            _textSize = textSection.Size;
        }

        _byName = new Dictionary<string, SymbolEntry<ulong>>(StringComparer.Ordinal);
        foreach (var s in _symbols)
        {
            if (s.PointedSectionIndex != 0 && s.Value != 0)
            {
                _byName.TryAdd(s.Name, s);
            }

            if (s.PointedSectionIndex != 0 && s.Value != 0 && s.Size >= 32 &&
                (s.Name.StartsWith("t$", StringComparison.Ordinal) || s.Name.StartsWith("hlt_", StringComparison.Ordinal)))
            {
                _typeSymbols[s.Value] = s.Name;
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

        Log($"types: {_types.Count}, functions: {functions.Count}, natives: {natives.Count}, globals: {globals.Count}, bad refs: {_badRefCount}");
        return new HlcMetadata
        {
            Types = _types,
            Functions = functions,
            Natives = natives,
            Globals = globals
        };
    }
}

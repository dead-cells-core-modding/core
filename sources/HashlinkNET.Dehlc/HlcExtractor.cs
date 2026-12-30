using System.Buffers.Binary;
using System.Text;
using ELFSharp;
using ELFSharp.ELF;
using ELFSharp.ELF.Sections;
using ELFSharp.ELF.Segments;
using HashlinkNET.Bytecode;

namespace HashlinkNET.Dehlc;

/// <summary>
/// Recovers Hashlink metadata from an AArch64 HL/C output (libnative-lib.so):
/// type graph, function table, native table and global table. Pure managed code:
/// the ELF is parsed directly and AArch64 instructions are decoded by a small
/// hand-written decoder, so no native disassembler is required.
/// </summary>
internal static class HlcExtractor
{
    public static HlcMetadata Extract(byte[] data, Action<string>? progress = null)
    {
        using var elf = LoadElf(data);
        return new Session(data, elf, progress).Run();
    }

    private static ELF<ulong> LoadElf(byte[] data)
    {
        var stream = new MemoryStream(data, writable: false);
        var kind = ELFReader.CheckELFType(stream);
        if (kind == Class.NotELF)
        {
            stream.Dispose();
            throw new InvalidDataException("Not an ELF file.");
        }
        if (kind != Class.Bit64)
        {
            stream.Dispose();
            throw new InvalidDataException("Only 64-bit ELF files are supported.");
        }

        ELF<ulong> elf;
        try
        {
            elf = ELFReader.Load<ulong>(stream, true);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            stream.Dispose();
            throw new InvalidDataException("Not a valid ELF file.", ex);
        }

        try
        {
            if (elf.Endianess != Endianess.LittleEndian)
            {
                throw new InvalidDataException("Only little-endian ELF files are supported.");
            }

            if (elf.Machine != Machine.AArch64)
            {
                throw new InvalidDataException("Only AArch64 ELF files are supported.");
            }

            return elf;
        }
        catch
        {
            elf.Dispose();
            throw;
        }
    }

    private static Dictionary<ulong, (uint Type, uint SymbolIndex, long Addend)> ReadRelocations(ELF<ulong> elf)
    {
        var relocations = new Dictionary<ulong, (uint Type, uint SymbolIndex, long Addend)>();
        foreach (var section in elf.Sections)
        {
            if (section.Type != SectionType.RelocationAddends)
            {
                continue;
            }

            var contents = section.GetContents();
            var count = contents.Length / 24;
            for (var i = 0; i < count; i++)
            {
                var o = i * 24;
                var rOffset = BinaryPrimitives.ReadUInt64LittleEndian(contents.AsSpan(o));
                var rInfo = BinaryPrimitives.ReadUInt64LittleEndian(contents.AsSpan(o + 8));
                var rAddend = BinaryPrimitives.ReadInt64LittleEndian(contents.AsSpan(o + 16));
                relocations[rOffset] = ((uint)(rInfo & 0xFFFFFFFF), (uint)(rInfo >> 32), rAddend);
            }
        }
        return relocations;
    }

    private sealed class Session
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
        private readonly Dictionary<ulong, ulong> _initGlobals = new();
        private readonly List<(ulong Payload, ulong GlobalAddr, string? GlobalSym)> _globalLinks = new();
        private readonly List<HlcTypeInfo> _types = new();
        private readonly List<ulong> _typeAddrs = new();
        private readonly List<bool> _typeDecoded = new();
        private readonly Dictionary<ulong, int> _addrToIdx = new();
        private readonly List<ulong> _badRefs = new();
        private readonly Dictionary<string, int> _typeByName = new(StringComparer.Ordinal);

        public Session(byte[] data, ELF<ulong> elf, Action<string>? log)
        {
            _data = data;
            _log = log;
            _segments = elf.Segments.Where(s => s.Type == SegmentType.Load).ToArray();
            _symbols = elf.Sections
                .OfType<SymbolTable<ulong>>()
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

        private void Log(string message) => _log?.Invoke(message);

        private SymbolEntry<ulong> Need(string name) =>
            _byName.TryGetValue(name, out var s) ? s : throw new InvalidDataException($"ELF symbol '{name}' was not found.");

        private static long Sext(long value, int bits)
        {
            var shift = 64 - bits;
            return (value << shift) >> shift;
        }

        private (ulong Value, string? Symbol) Resolve(ulong slot)
            => ResolvePointer(slot, ReadUInt64(slot));

        private ulong Ptr(ulong addr) => Resolve(addr).Value;

        private bool TryGetOffset(ulong vaddr, out int offset)
        {
            foreach (var s in _segments)
            {
                if (vaddr >= s.Address && vaddr < s.Address + (ulong)s.FileSize)
                {
                    offset = checked((int)((ulong)s.Offset + (vaddr - s.Address)));
                    return true;
                }
            }
            offset = -1;
            return false;
        }

        private bool IsMapped(ulong vaddr)
        {
            foreach (var s in _segments)
            {
                if (vaddr >= s.Address && vaddr < s.Address + s.Size)
                {
                    return true;
                }
            }
            return false;
        }

        private uint ReadUInt32(ulong vaddr)
        {
            if (!TryGetOffset(vaddr, out var o) || o + 4 > _data.Length)
            {
                return 0;
            }

            return BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(o));
        }

        private ulong ReadUInt64(ulong vaddr)
        {
            if (!TryGetOffset(vaddr, out var o) || o + 8 > _data.Length)
            {
                return 0;
            }

            return BinaryPrimitives.ReadUInt64LittleEndian(_data.AsSpan(o));
        }

        private string? ReadUtf16(ulong vaddr)
        {
            if (vaddr == 0 || !TryGetOffset(vaddr, out var o))
            {
                return null;
            }

            var end = o;
            while (end + 1 < _data.Length && (_data[end] != 0 || _data[end + 1] != 0))
            {
                end += 2;
            }

            return Encoding.Unicode.GetString(_data, o, end - o);
        }

        private (ulong Value, string? Symbol) ResolvePointer(ulong slot, ulong raw)
        {
            if (!_relocations.TryGetValue(slot, out var rel))
            {
                return (raw, null);
            }

            if (rel.Type == 1027) // R_AARCH64_RELATIVE
            {
                return (unchecked((ulong)rel.Addend), null);
            }

            if (rel.SymbolIndex != 0 && rel.SymbolIndex < _symbols.Length)
            {
                var sym = _symbols[(int)rel.SymbolIndex];
                return (unchecked(sym.Value + (ulong)rel.Addend), sym.Name);
            }
            return (unchecked((ulong)rel.Addend), null);
        }

        private static string? NameFromSymbol(string? symbol)
        {
            if (symbol == null)
            {
                return null;
            }

            return symbol.StartsWith("t$", StringComparison.Ordinal) ? symbol[2..] : symbol;
        }

        private string? PltSymbol(ulong a)
        {
            if (_pltCache.TryGetValue(a, out var cached))
            {
                return cached;
            }

            string? name = null;
            var w0 = ReadUInt32(a);
            var w1 = ReadUInt32(a + 4);
            if ((w0 & 0x9F000000) == 0x90000000 && (w1 & 0xFFC00000) == 0xF9400000)
            {
                var immlo = (w0 >> 29) & 3u;
                var immhi = (w0 >> 5) & 0x7FFFFu;
                var imm = Sext(((long)immhi << 2) | immlo, 21) << 12;
                var page = (ulong)((long)(a & ~0xFFFUL) + imm);
                var slot = page + ((w1 >> 10) & 0xFFFu) * 8;
                if (_relocations.TryGetValue(slot, out var rel) && rel.SymbolIndex != 0 &&
                    rel.SymbolIndex < _symbols.Length)
                {
                    name = _symbols[(int)rel.SymbolIndex].Name;
                }
            }
            _pltCache[a] = name;
            return name;
        }

        private static void ClearWritten(DecodedInsn ins, Action<int> clear)
        {
            switch (ins.Kind)
            {
                case Arm64Kind.Adrp:
                case Arm64Kind.WriteRd:
                case Arm64Kind.AddImmediate:
                case Arm64Kind.Load:
                case Arm64Kind.MovReg:
                    if (ins.Rd != 31)
                    {
                        clear(ins.Rd);
                    }

                    break;
                case Arm64Kind.LoadPair:
                    if (ins.Rd != 31)
                    {
                        clear(ins.Rd);
                    }

                    if (ins.Rt2 != 31)
                    {
                        clear(ins.Rt2);
                    }

                    if (ins.WriteBack && ins.Rn != 31)
                    {
                        clear(ins.Rn);
                    }

                    break;
            }
        }

        private void ScanTailStubs()
        {
            if (_textSize < 8)
            {
                return;
            }

            var end = _textAddress + _textSize;
            var window = Math.Min(0x1000UL, _textSize);
            var i = (end - window) & ~3UL;
            while (i + 8 <= end)
            {
                var w1 = ReadUInt32(i);
                var w2 = ReadUInt32(i + 4);
                var isLdr = (w1 & 0xFFC00000) == 0xF9400000 && (w1 & 31) == ((w1 >> 5) & 31);
                var isB = (w2 & 0xFC000000) == 0x14000000;
                if (isLdr && isB)
                {
                    var reg = (int)(w1 & 31);
                    long disp = ((w1 >> 10) & 0xFFF) * 8;
                    var back = (ulong)((long)(i + 4) + (Sext(w2 & 0x03FFFFFF, 26) << 2));
                    _stubs[i] = (reg, disp, back);
                    i += 8;
                }
                else
                {
                    i += 4;
                }
            }
        }

        // ---------------------------------------------------------------- wiring

        private void DecodeWiring(string fnName)
        {
            var fn = Need(fnName);
            var pages = new Dictionary<int, ulong>();
            var val = new Dictionary<int, ulong>();
            var syms = new Dictionary<int, string>();
            void Clear(int r)
            {
                pages.Remove(r);
                val.Remove(r);
                syms.Remove(r);
            }

            var end = fn.Value + fn.Size;
            for (var pc = fn.Value; pc + 4 <= end; pc += 4)
            {
                var ins = Arm64Decoder.Decode(ReadUInt32(pc), pc);
                var handled = false;
                switch (ins.Kind)
                {
                    case Arm64Kind.Adrp:
                        pages[ins.Rd] = (ulong)ins.Immediate;
                        val.Remove(ins.Rd);
                        syms.Remove(ins.Rd);
                        handled = true;
                        break;
                    case Arm64Kind.AddImmediate:
                        if (ins.Is64 && pages.TryGetValue(ins.Rn, out var page))
                        {
                            val[ins.Rd] = page + (ulong)ins.Immediate;
                            syms.Remove(ins.Rd);
                            handled = true;
                        }
                        break;
                    case Arm64Kind.Load:
                        if (ins.Is64)
                        {
                            if (ins.IsLiteral)
                            {
                                var v = Resolve((ulong)ins.Immediate);
                                val[ins.Rd] = v.Value;
                                if (v.Symbol != null)
                                {
                                    syms[ins.Rd] = v.Symbol;
                                }
                                else
                                {
                                    syms.Remove(ins.Rd);
                                }

                                handled = true;
                            }
                            else if (pages.TryGetValue(ins.Rn, out var basePage))
                            {
                                var v = Resolve(basePage + (ulong)ins.Immediate);
                                val[ins.Rd] = v.Value;
                                if (v.Symbol != null)
                                {
                                    syms[ins.Rd] = v.Symbol;
                                }
                                else
                                {
                                    syms.Remove(ins.Rd);
                                }

                                handled = true;
                            }
                        }
                        break;
                    case Arm64Kind.Store:
                        if (syms.TryGetValue(ins.Rn, out var baseSym) && val.TryGetValue(ins.Rd, out var srcVal))
                        {
                            if (ins.Immediate == 8)
                            {
                                _init[val[ins.Rn]] = srcVal;
                            }
                            else if (ins.Immediate == 0)
                            {
                                _initGlobals[val[ins.Rn]] = srcVal;
                            }

                            handled = true;
                        }
                        else if (val.TryGetValue(ins.Rn, out var payloadAddr) &&
                                 val.TryGetValue(ins.Rd, out var srcVal2) &&
                                 ins.Immediate is 0x18 or 0x38)
                        {
                            _globalLinks.Add((payloadAddr, srcVal2, syms.GetValueOrDefault(ins.Rd)));
                            handled = true;
                        }
                        break;
                    case Arm64Kind.StorePair:
                        if (val.TryGetValue(ins.Rn, out var stpPayload) &&
                            val.TryGetValue(ins.Rd, out var stpSrc) &&
                            ins.Immediate is 0x18 or 0x38)
                        {
                            _globalLinks.Add((stpPayload, stpSrc, syms.GetValueOrDefault(ins.Rd)));
                        }

                        handled = true;
                        break;
                    case Arm64Kind.MovReg:
                        CopyReg(ins.Rn, ins.Rd, pages, val, syms);
                        handled = true;
                        break;
                    case Arm64Kind.B:
                        if (_stubs.TryGetValue((ulong)ins.Immediate, out var stub) &&
                            pages.TryGetValue(stub.Reg, out var stubPage))
                        {
                            var v = Resolve(stubPage + (ulong)stub.Disp);
                            val[stub.Reg] = v.Value;
                            if (v.Symbol != null)
                            {
                                syms[stub.Reg] = v.Symbol;
                            }
                            else
                            {
                                syms.Remove(stub.Reg);
                            }

                            handled = true;
                        }
                        break;
                    case Arm64Kind.Bl:
                    case Arm64Kind.Blr:
                        for (var r = 0; r <= 18; r++)
                        {
                            Clear(r);
                        }

                        Clear(30);
                        handled = true;
                        break;
                }
                if (!handled)
                {
                    ClearWritten(ins, Clear);
                }
            }
            Log($"{fnName}: {_init.Count} type payloads, {_globalLinks.Count} global links");
        }

        private static void CopyReg(int src, int dst,
            Dictionary<int, ulong> pages, Dictionary<int, ulong> val, Dictionary<int, string> syms)
        {
            if (pages.TryGetValue(src, out var p))
            {
                pages[dst] = p;
            }
            else
            {
                pages.Remove(dst);
            }

            if (val.TryGetValue(src, out var v))
            {
                val[dst] = v;
            }
            else
            {
                val.Remove(dst);
            }

            if (syms.TryGetValue(src, out var s))
            {
                syms[dst] = s;
            }
            else
            {
                syms.Remove(dst);
            }
        }

        // ---------------------------------------------------------------- type graph

        private int GetIdx(ulong addr)
        {
            if (addr == 0)
            {
                return -1;
            }

            if (!IsMapped(addr) || ReadUInt32(addr) > 23)
            {
                _badRefs.Add(addr);
                return -1;
            }
            if (_addrToIdx.TryGetValue(addr, out var idx))
            {
                return idx;
            }

            idx = _types.Count;
            _addrToIdx[addr] = idx;
            _types.Add(new HlcTypeInfo { Symbol = _typeSymbols.GetValueOrDefault(addr) });
            _typeAddrs.Add(addr);
            _typeDecoded.Add(false);
            return idx;
        }

        private void BuildInitialTypeList()
        {
            foreach (var addr in _typeSymbols.Keys.OrderBy(a => a))
            {
                var idx = GetIdx(addr);
                if (idx >= 0)
                {
                    _types[idx].Symbol = _typeSymbols[addr];
                }
            }
        }

        private void DecodePendingTypes()
        {
            for (var i = 0; i < _types.Count; i++)
            {
                if (_typeDecoded[i])
                {
                    continue;
                }

                _typeDecoded[i] = true;
                DecodeType(i);
            }
        }

        private void DecodeType(int idx)
        {
            var t = _types[idx];
            var addr = _typeAddrs[idx];
            var kind = (int)ReadUInt32(addr);
            t.Kind = kind;
            var payload = _init.GetValueOrDefault(addr, 0UL);
            switch (kind)
            {
                case 11:
                case 21:
                {
                    if (payload == 0)
                    {
                        Log($"missing Obj payload for {t.Symbol ?? addr.ToString("x")}");
                        return;
                    }
                    var nfields = (int)ReadUInt32(payload);
                    var nproto = (int)ReadUInt32(payload + 4);
                    var nbindings = (int)ReadUInt32(payload + 8);
                    t.Name = ReadUtf16(Ptr(payload + 16)) ?? "";
                    t.Super = GetIdx(Ptr(payload + 24));
                    var faddr = Ptr(payload + 32);
                    for (var j = 0; j < nfields; j++)
                    {
                        var fname = ReadUtf16(Ptr(faddr + (ulong)(j * 24))) ?? "";
                        var ftype = GetIdx(Ptr(faddr + (ulong)(j * 24 + 8)));
                        t.Fields.Add((fname, ftype));
                    }
                    var paddr = Ptr(payload + 40);
                    for (var j = 0; j < nproto; j++)
                    {
                        var pname = ReadUtf16(Ptr(paddr + (ulong)(j * 24))) ?? "";
                        var findex = (int)ReadUInt32(paddr + (ulong)(j * 24 + 8));
                        var pindex = (int)ReadUInt32(paddr + (ulong)(j * 24 + 12));
                        t.Protos.Add((pname, findex, pindex));
                    }
                    var baddr = Ptr(payload + 48);
                    for (var j = 0; j < nbindings; j++)
                    {
                        var fid = (int)ReadUInt32(baddr + (ulong)(j * 8));
                        var fn = (int)ReadUInt32(baddr + (ulong)(j * 8 + 4));
                        t.Bindings.Add((fid, fn));
                    }
                    break;
                }
                case 10:
                case 20:
                {
                    if (payload == 0)
                    {
                        Log($"missing Fun payload for {t.Symbol ?? addr.ToString("x")}");
                        return;
                    }
                    var argsPtr = Ptr(payload);
                    t.Ret = GetIdx(Ptr(payload + 8));
                    var nargs = (int)ReadUInt32(payload + 16);
                    var args = new int[nargs];
                    for (var j = 0; j < nargs; j++)
                        {
                            args[j] = GetIdx(Ptr(argsPtr + (ulong)(j * 8)));
                        }

                        t.Args = args;
                    break;
                }
                case 18:
                {
                    if (payload == 0)
                    {
                        Log($"missing Enum payload for {t.Symbol ?? addr.ToString("x")}");
                        return;
                    }
                    t.Name = ReadUtf16(Ptr(payload)) ?? "";
                    var ncon = (int)ReadUInt32(payload + 8);
                    var conAddr = Ptr(payload + 16);
                    for (var j = 0; j < ncon; j++)
                    {
                        var co = conAddr + (ulong)(j * 40);
                        var cname = ReadUtf16(Ptr(co)) ?? "";
                        var nparams = (int)ReadUInt32(co + 8);
                        var paramsPtr = Ptr(co + 16);
                        var ps = new int[nparams];
                        for (var k = 0; k < nparams; k++)
                            {
                                ps[k] = GetIdx(Ptr(paramsPtr + (ulong)(k * 8)));
                            }

                            t.Constructs.Add((cname, ps));
                    }
                    break;
                }
                case 15:
                {
                    if (payload == 0)
                    {
                        Log($"missing Virtual payload for {t.Symbol ?? addr.ToString("x")}");
                        return;
                    }
                    var faddr = Ptr(payload);
                    var nf = (int)ReadUInt32(payload + 8);
                    for (var j = 0; j < nf; j++)
                    {
                        var fname = ReadUtf16(Ptr(faddr + (ulong)(j * 24))) ?? "";
                        var ftype = GetIdx(Ptr(faddr + (ulong)(j * 24 + 8)));
                        t.Fields.Add((fname, ftype));
                    }
                    break;
                }
                case 14:
                case 19:
                case 22:
                    t.Param = payload != 0 ? GetIdx(payload) : -1;
                    break;
                case 17:
                    t.Name = NameFromSymbol(t.Symbol) ?? "";
                    break;
                case 12:
                    t.Param = -1;
                    break;
            }
        }

        // ---------------------------------------------------------------- functions

        private List<HlcFunctionInfo> DecodeFunctions()
        {
            var ptrs = Need("hl_functions_ptrs");
            var typesSym = Need("hl_functions_types");
            var count = (int)(ptrs.Size / 8);
            var list = new List<HlcFunctionInfo>(count);
            for (var i = 0; i < count; i++)
            {
                var f = Resolve(ptrs.Value + (ulong)(i * 8));
                var tv = Resolve(typesSym.Value + (ulong)(i * 8));
                var ti = _addrToIdx.TryGetValue(tv.Value, out var existing) ? existing : GetIdx(tv.Value);
                list.Add(new HlcFunctionInfo
                {
                    Index = i,
                    Name = f.Symbol ?? "",
                    Type = ti
                });
            }
            return list;
        }

        private List<HlcNativeInfo> ClassifyNatives(List<HlcFunctionInfo> functions)
        {
            var referenced = new HashSet<int>();
            foreach (var t in _types)
            {
                if (t.Kind is not (11 or 21))
                {
                    continue;
                }

                foreach (var p in t.Protos)
                {
                    referenced.Add(p.FIndex);
                }

                foreach (var b in t.Bindings)
                {
                    referenced.Add(b.FunctionIndex);
                }
            }

            var classNames = _types
                .Where(t => t.Kind is 11 or 21 or 18 && !string.IsNullOrEmpty(t.Name))
                .Select(t => t.Name!.Replace('.', '_'))
                .Distinct(StringComparer.Ordinal)
                .OrderByDescending(s => s.Length)
                .ToList();

            bool IsClassMember(string nm)
            {
                foreach (var c in classNames)
                {
                    if (nm.Length > c.Length && nm.StartsWith(c, StringComparison.Ordinal) && nm[c.Length] == '_')
                    {
                        return true;
                    }
                }

                return false;
            }

            static bool IsClosureName(string nm)
            {
                if (nm.StartsWith("fun$", StringComparison.Ordinal) || nm.StartsWith("wrapt$fun_", StringComparison.Ordinal))
                {
                    return true;
                }

                var p = nm.LastIndexOf("__$", StringComparison.Ordinal);
                if (p < 0 || p + 3 >= nm.Length)
                {
                    return false;
                }

                for (var i = p + 3; i < nm.Length; i++)
                {
                    if (!char.IsDigit(nm[i]))
                    {
                        return false;
                    }
                }

                return true;
            }

            var natives = new List<HlcNativeInfo>();
            foreach (var f in functions)
            {
                if (referenced.Contains(f.Index))
                {
                    continue;
                }

                var nm = f.Name;
                if (IsClosureName(nm) || IsClassMember(nm))
                {
                    continue;
                }

                var sep = nm.IndexOf('_');
                if (sep <= 0)
                {
                    continue;
                }

                var prefix = nm[..sep];
                natives.Add(new HlcNativeInfo
                {
                    Lib = prefix == "hl" ? "std" : prefix,
                    Name = nm[(sep + 1)..],
                    FIndex = f.Index,
                    Type = f.Type,
                    Symbol = nm
                });
            }
            return natives;
        }

        // ---------------------------------------------------------------- globals

        private List<(ulong Addr, string? Sym)> DecodeRoots()
        {
            var fn = Need("hl_init_roots");
            var pages = new Dictionary<int, ulong>();
            var val = new Dictionary<int, ulong>();
            var syms = new Dictionary<int, string>();
            var roots = new List<(ulong, string?)>();

            void Clear(int r)
            {
                pages.Remove(r);
                val.Remove(r);
                syms.Remove(r);
            }
            void ClearCaller()
            {
                for (var r = 0; r <= 18; r++)
                {
                    Clear(r);
                }

                Clear(30);
            }

            var end = fn.Value + fn.Size;
            for (var pc = fn.Value; pc + 4 <= end; pc += 4)
            {
                var ins = Arm64Decoder.Decode(ReadUInt32(pc), pc);
                var handled = false;
                switch (ins.Kind)
                {
                    case Arm64Kind.Adrp:
                        pages[ins.Rd] = (ulong)ins.Immediate;
                        val.Remove(ins.Rd);
                        syms.Remove(ins.Rd);
                        handled = true;
                        break;
                    case Arm64Kind.AddImmediate:
                        if (ins.Is64 && pages.TryGetValue(ins.Rn, out var page))
                        {
                            val[ins.Rd] = page + (ulong)ins.Immediate;
                            syms.Remove(ins.Rd);
                            handled = true;
                        }
                        break;
                    case Arm64Kind.Load:
                        if (ins.Is64)
                        {
                            if (ins.IsLiteral)
                            {
                                var v = Resolve((ulong)ins.Immediate);
                                val[ins.Rd] = v.Value;
                                if (v.Symbol != null)
                                {
                                    syms[ins.Rd] = v.Symbol;
                                }
                                else
                                {
                                    syms.Remove(ins.Rd);
                                }

                                handled = true;
                            }
                            else if (pages.TryGetValue(ins.Rn, out var basePage))
                            {
                                var v = Resolve(basePage + (ulong)ins.Immediate);
                                val[ins.Rd] = v.Value;
                                if (v.Symbol != null)
                                {
                                    syms[ins.Rd] = v.Symbol;
                                }
                                else
                                {
                                    syms.Remove(ins.Rd);
                                }

                                handled = true;
                            }
                        }
                        break;
                    case Arm64Kind.MovReg:
                        CopyReg(ins.Rn, ins.Rd, pages, val, syms);
                        handled = true;
                        break;
                    case Arm64Kind.Bl:
                        if (PltSymbol((ulong)ins.Immediate) == "hl_add_root" && val.TryGetValue(0, out var gv))
                        {
                            roots.Add((gv, syms.GetValueOrDefault(0)));
                        }

                        ClearCaller();
                        handled = true;
                        break;
                    case Arm64Kind.Blr:
                        ClearCaller();
                        handled = true;
                        break;
                    case Arm64Kind.B:
                    case Arm64Kind.Br:
                    case Arm64Kind.Ret:
                        pages.Clear();
                        val.Clear();
                        syms.Clear();
                        handled = true;
                        break;
                }
                if (!handled)
                {
                    ClearWritten(ins, Clear);
                }
            }
            return roots;
        }

        private Dictionary<string, ulong> DecodeEnumInit()
        {
            var fn = Need("fun$init");
            var pages = new Dictionary<int, ulong>();
            var val = new Dictionary<int, ulong>();
            var syms = new Dictionary<int, string>();
            var tag = new Dictionary<int, ulong>();
            var records = new Dictionary<string, ulong>(StringComparer.Ordinal);

            void Clear(int r)
            {
                pages.Remove(r);
                val.Remove(r);
                syms.Remove(r);
                tag.Remove(r);
            }
            void ClearCaller()
            {
                for (var r = 0; r <= 18; r++)
                {
                    Clear(r);
                }

                Clear(30);
            }

            var end = fn.Value + fn.Size;
            for (var pc = fn.Value; pc + 4 <= end; pc += 4)
            {
                var ins = Arm64Decoder.Decode(ReadUInt32(pc), pc);
                var handled = false;
                ulong? castT = null;
                switch (ins.Kind)
                {
                    case Arm64Kind.Adrp:
                        pages[ins.Rd] = (ulong)ins.Immediate;
                        val.Remove(ins.Rd);
                        syms.Remove(ins.Rd);
                        tag.Remove(ins.Rd);
                        handled = true;
                        break;
                    case Arm64Kind.AddImmediate:
                        if (ins.Is64 && pages.TryGetValue(ins.Rn, out var page))
                        {
                            val[ins.Rd] = page + (ulong)ins.Immediate;
                            syms.Remove(ins.Rd);
                            tag.Remove(ins.Rd);
                            handled = true;
                        }
                        break;
                    case Arm64Kind.Load:
                        if (ins.Is64)
                        {
                            if (ins.IsLiteral)
                            {
                                var v = Resolve((ulong)ins.Immediate);
                                val[ins.Rd] = v.Value;
                                if (v.Symbol != null)
                                {
                                    syms[ins.Rd] = v.Symbol;
                                }
                                else
                                {
                                    syms.Remove(ins.Rd);
                                }

                                tag.Remove(ins.Rd);
                                handled = true;
                            }
                            else if (pages.TryGetValue(ins.Rn, out var basePage))
                            {
                                var v = Resolve(basePage + (ulong)ins.Immediate);
                                val[ins.Rd] = v.Value;
                                if (v.Symbol != null)
                                {
                                    syms[ins.Rd] = v.Symbol;
                                }
                                else
                                {
                                    syms.Remove(ins.Rd);
                                }

                                tag.Remove(ins.Rd);
                                handled = true;
                            }
                        }
                        break;
                    case Arm64Kind.MovReg:
                        CopyReg(ins.Rn, ins.Rd, pages, val, syms);
                        if (tag.TryGetValue(ins.Rn, out var tv))
                        {
                            tag[ins.Rd] = tv;
                        }
                        else
                        {
                            tag.Remove(ins.Rd);
                        }

                        handled = true;
                        break;
                    case Arm64Kind.Store:
                        if (syms.TryGetValue(ins.Rn, out var gsym) && gsym.StartsWith("g$", StringComparison.Ordinal) &&
                            tag.TryGetValue(ins.Rd, out var storedType))
                        {
                            records[gsym] = storedType;
                        }

                        handled = true;
                        break;
                    case Arm64Kind.Bl:
                        if (PltSymbol((ulong)ins.Immediate) == "hl_dyn_castp" && val.TryGetValue(2, out var target))
                        {
                            castT = target;
                        }

                        ClearCaller();
                        if (castT != null)
                        {
                            tag[0] = castT.Value;
                        }

                        handled = true;
                        break;
                    case Arm64Kind.Blr:
                    case Arm64Kind.B:
                    case Arm64Kind.Br:
                    case Arm64Kind.Ret:
                        ClearCaller();
                        handled = true;
                        break;
                }
                if (!handled)
                {
                    void Clear4(int r)
                    {
                        pages.Remove(r);
                        val.Remove(r);
                        syms.Remove(r);
                        tag.Remove(r);
                    }
                    ClearWritten(ins, Clear4);
                }
            }
            return records;
        }

        private List<HlcGlobalInfo> DecodeGlobals()
        {
            var roots = DecodeRoots();
            var globalsSym = _symbols
                .Where(s => s.PointedSectionIndex != 0 && s.Value != 0 && s.Name.StartsWith("g$", StringComparison.Ordinal))
                .ToList();
            var gByAddr = new Dictionary<ulong, string>();
            foreach (var s in globalsSym)
            {
                gByAddr.TryAdd(s.Value, s.Name);
            }

            var rootAddrs = new List<ulong>();
            var rootSet = new HashSet<ulong>();
            foreach (var (addr, _) in roots)
            {
                if (rootSet.Add(addr))
                {
                    rootAddrs.Add(addr);
                }
            }

            var unrooted = globalsSym.Where(s => !rootSet.Contains(s.Value)).ToList();
            Log($"hl_add_root calls: {roots.Count}, g$ symbols: {globalsSym.Count}, rooted: {rootAddrs.Count}, unrooted: {unrooted.Count}");

            for (var i = 0; i < _types.Count; i++)
            {
                var t = _types[i];
                if (!string.IsNullOrEmpty(t.Name) && t.Kind is 11 or 21 or 18)
                {
                    _typeByName.TryAdd(t.Name, i);
                }
            }

            var payloadToType = new Dictionary<ulong, ulong>();
            foreach (var (typeAddr, payload) in _init)
            {
                if (_addrToIdx.TryGetValue(typeAddr, out var ti) && _types[ti].Kind is 11 or 21 or 18)
                {
                    payloadToType[payload] = typeAddr;
                }
            }
            var ownersByGlobal = new Dictionary<ulong, HashSet<int>>();
            foreach (var (payload, gaddr, _) in _globalLinks)
            {
                if (payloadToType.TryGetValue(payload, out var typeAddr) && _addrToIdx.TryGetValue(typeAddr, out var ti))
                {
                    if (!ownersByGlobal.TryGetValue(gaddr, out var set))
                    {
                        ownersByGlobal[gaddr] = set = new HashSet<int>();
                    }

                    set.Add(ti);
                }
            }

            int? Companion(int tidx)
            {
                var nm = _types[tidx].Name;
                if (string.IsNullOrEmpty(nm))
                {
                    return null;
                }

                var parts = nm.Split('.');
                parts[^1] = "$" + parts[^1];
                var cand = string.Join('.', parts);
                if (_typeByName.TryGetValue(cand, out var j) && _types[j].Kind is 11 or 21 or 18)
                {
                    return j;
                }

                return null;
            }

            var enumCtorGlobals = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < _types.Count; i++)
            {
                var t = _types[i];
                if (t.Kind == 18 && t.Symbol != null)
                {
                    var baseName = "g$" + t.Symbol[2..];
                    foreach (var (cname, _) in t.Constructs)
                    {
                        if (!string.IsNullOrEmpty(cname))
                        {
                            enumCtorGlobals.TryAdd(baseName + "_" + cname, i);
                        }
                    }
                }
            }

            var enumInit = new Dictionary<string, int>(StringComparer.Ordinal);
            var badCast = 0;
            foreach (var (gsym, taddr) in DecodeEnumInit())
            {
                if (_addrToIdx.TryGetValue(taddr, out var ti) && _types[ti].Kind is 11 or 18 or 21)
                {
                    enumInit[gsym] = ti;
                }
                else
                {
                    badCast++;
                }
            }

            var nameCompanion = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
            for (var i = 0; i < _types.Count; i++)
            {
                var nm = _types[i].Name;
                if (string.IsNullOrEmpty(nm) || _types[i].Kind is not (11 or 21 or 18))
                {
                    continue;
                }

                var parts = nm.Split('.');
                var simple = parts[^1];
                if (!simple.StartsWith('$') || simple.Length <= 1)
                {
                    continue;
                }

                var hname = "g$_" + string.Join("_", parts[..^1].Append(simple[1..]));
                if (!nameCompanion.TryGetValue(hname, out var set))
                {
                    nameCompanion[hname] = set = new HashSet<int>();
                }

                set.Add(i);
            }
            var nameCompanionSingle = nameCompanion.Where(kv => kv.Value.Count == 1)
                .ToDictionary(kv => kv.Key, kv => kv.Value.First(), StringComparer.Ordinal);

            var special = new Dictionary<string, int>(StringComparer.Ordinal);
            if (_typeByName.TryGetValue("hl.CoreType", out var coreType))
            {
                foreach (var gn in new[] { "g$_Int", "g$_Float", "g$_Bool", "g$_Dynamic" })
                {
                    special[gn] = coreType;
                }
            }

            if (_typeByName.TryGetValue("haxe.ds.StringMap", out var stringMap))
            {
                special["g$__types__"] = stringMap;
            }

            (int Type, string How) GlobalType(ulong gaddr, string? gsym)
            {
                if (ownersByGlobal.TryGetValue(gaddr, out var owners))
                {
                    // A class-object global is named after the class that owns it. When
                    // several types share one global (Array* specialisations all use the
                    // ArrayBase class object), the name identifies the intended owner even
                    // though another sibling may also have a `$` companion type.
                    if (gsym != null)
                    {
                        foreach (var o in owners.OrderBy(x => x))
                        {
                            var nm = _types[o].Name;
                            if (string.IsNullOrEmpty(nm))
                            {
                                continue;
                            }

                            if ("g$_" + nm.Replace('.', '_') != gsym)
                            {
                                continue;
                            }

                            var c = Companion(o);
                            if (c != null)
                            {
                                return (c.Value, "companion");
                            }

                            if (_types[o].Kind is 11 or 21)
                            {
                                return (o, "self");
                            }
                        }
                    }
                    foreach (var o in owners.OrderBy(x => x))
                    {
                        var c = Companion(o);
                        if (c != null)
                        {
                            return (c.Value, "companion");
                        }
                    }
                    foreach (var o in owners.OrderBy(x => x))
                    {
                        if (_types[o].Kind is 11 or 21)
                        {
                            return (o, "self");
                        }
                    }
                }
                if (gsym != null)
                {
                    if (enumInit.TryGetValue(gsym, out var ei))
                    {
                        return (ei, "enum-init");
                    }

                    if (enumCtorGlobals.TryGetValue(gsym, out var ec))
                    {
                        return (ec, "enum-ctor");
                    }

                    if (nameCompanionSingle.TryGetValue(gsym, out var nc))
                    {
                        return (nc, "name-companion");
                    }

                    if (special.TryGetValue(gsym, out var sp))
                    {
                        return (sp, "inferred");
                    }
                }
                return (-1, "unknown");
            }

            foreach (var t in _types)
            {
                t.GlobalValue = 0;
            }

            var globals = new List<HlcGlobalInfo>(rootAddrs.Count + unrooted.Count);
            var indexOfAddr = new Dictionary<ulong, int>();
            foreach (var a in rootAddrs)
            {
                var gsym = gByAddr.GetValueOrDefault(a);
                var (ti, how) = GlobalType(a, gsym);
                indexOfAddr[a] = globals.Count;
                globals.Add(new HlcGlobalInfo
                {
                    Index = globals.Count,
                    Symbol = gsym ?? "",
                    Type = ti,
                    How = how,
                    Rooted = true
                });
            }
            foreach (var s in unrooted)
            {
                var (ti, how) = GlobalType(s.Value, s.Name);
                indexOfAddr[s.Value] = globals.Count;
                globals.Add(new HlcGlobalInfo
                {
                    Index = globals.Count,
                    Symbol = s.Name,
                    Type = ti,
                    How = how,
                    Rooted = false
                });
            }
            foreach (var (gaddr, owners) in ownersByGlobal)
            {
                if (!indexOfAddr.TryGetValue(gaddr, out var idx))
                {
                    continue;
                }

                foreach (var o in owners)
                {
                    _types[o].GlobalValue = idx + 1;
                }
            }
            var unknown = globals.Count(g => g.Type < 0);
            Log($"globals: {globals.Count}, enum-init: {enumInit.Count}, unknown: {unknown}");
            return globals;
        }

        // ---------------------------------------------------------------- run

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

            Log($"types: {_types.Count}, functions: {functions.Count}, natives: {natives.Count}, globals: {globals.Count}, bad refs: {_badRefs.Count}");
            return new HlcMetadata
            {
                Types = _types,
                Functions = functions,
                Natives = natives,
                Globals = globals
            };
        }
    }
}

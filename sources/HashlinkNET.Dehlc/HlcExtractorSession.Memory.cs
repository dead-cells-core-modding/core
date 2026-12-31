using System.Buffers.Binary;
using System.Text;
using LibObjectFile.Elf;

namespace HashlinkNET.Dehlc;

internal sealed partial class HlcExtractorSession
{
    private static Dictionary<ulong, (uint Type, uint SymbolIndex, long Addend)> ReadRelocations(ElfFile elf)
    {
        var relocations = new Dictionary<ulong, (uint Type, uint SymbolIndex, long Addend)>();
        foreach (var section in elf.Sections)
        {
            if (section.Type != ElfSectionType.RelocationAddends || section is not ElfRelocationTable table)
            {
                continue;
            }

            foreach (var entry in table.Entries)
            {
                relocations[entry.Offset] = (entry.Type.Value, entry.SymbolIndex, entry.Addend);
            }
        }
        return relocations;
    }

    private List<ulong> ResolveTypeGOTSlots()
    {
        var gotByType = new Dictionary<ulong, ulong>();
        foreach (var (slot, relocation) in _relocations)
        {
            // R_AARCH64_GLOB_DAT: the GOT slot receives the address of the symbol.
            if (relocation.Type != 1025
                || relocation.SymbolIndex == 0
                || relocation.SymbolIndex >= _symbols.Length)
            {
                continue;
            }

            var typeAddress = _symbols[(int)relocation.SymbolIndex].Value;
            if (!_addrToIdx.ContainsKey(typeAddress))
            {
                continue;
            }

            if (!gotByType.TryGetValue(typeAddress, out var existing) || slot < existing)
            {
                gotByType[typeAddress] = slot;
            }
        }

        return _typeAddrs.Select(addr => gotByType.GetValueOrDefault(addr)).ToList();
    }

    private List<ulong> ResolveGlobalGOTSlots()
    {
        var addressToIndex = new Dictionary<ulong, int>(_globalAddresses.Count);
        for (var i = 0; i < _globalAddresses.Count; i++)
        {
            addressToIndex[_globalAddresses[i]] = i;
        }
        var result = new ulong[_globalAddresses.Count];
        foreach (var (slot, relocation) in _relocations)
        {
            if (relocation.SymbolIndex == 0 || relocation.SymbolIndex >= _symbols.Length)
            {
                continue;
            }

            var address = _symbols[(int)relocation.SymbolIndex].Value;
            if (!addressToIndex.TryGetValue(address, out var index))
            {
                continue;
            }
            if (relocation.Type == 1025 && (result[index] == 0 || slot < result[index]))
            {
                result[index] = slot;
            }
        }
        return [.. result];
    }

    private List<(ulong GlobalAddress, ulong Slot)> ResolveGlobalAbsRelocations()
    {
        var addressSet = new HashSet<ulong>(_globalAddresses);
        var result = new List<(ulong, ulong)>();
        foreach (var (slot, relocation) in _relocations)
        {
            if (relocation.Type != 257 ||
                relocation.SymbolIndex == 0 ||
                relocation.SymbolIndex >= _symbols.Length)
            {
                continue;
            }

            var address = _symbols[(int)relocation.SymbolIndex].Value;
            if (addressSet.Contains(address))
            {
                result.Add((address, slot));
            }
        }
        result.Sort((a, b) => a.Item2.CompareTo(b.Item2));
        return result;
    }

    private void Log(string message) => _log?.Invoke(message);

    private ElfSymbol Need(string name) =>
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
            if (vaddr >= s.VirtualAddress && vaddr < s.VirtualAddress + s.Range.Size)
            {
                offset = checked((int)(s.Range.Position + (vaddr - s.VirtualAddress)));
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
            if (vaddr >= s.VirtualAddress && vaddr < s.VirtualAddress + s.SizeInMemory)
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
            return (unchecked(sym.Value + (ulong)rel.Addend), sym.Name.Value);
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
                name = _symbols[(int)rel.SymbolIndex].Name.Value;
            }
        }
        _pltCache[a] = name;
        return name;
    }

    private sealed class Registers
    {
        public readonly Dictionary<int, ulong> Pages = new();
        public readonly Dictionary<int, ulong> Values = new();
        public readonly Dictionary<int, string> Symbols = new();
        public readonly Dictionary<int, ulong> Tags = new();

        public void Clear(int register)
        {
            Pages.Remove(register);
            Values.Remove(register);
            Symbols.Remove(register);
            Tags.Remove(register);
        }

        public void ClearCaller()
        {
            for (var r = 0; r <= 18; r++)
            {
                Clear(r);
            }

            Clear(30);
        }

        public void ClearAll()
        {
            Pages.Clear();
            Values.Clear();
            Symbols.Clear();
            Tags.Clear();
        }

        public void Copy(int src, int dst)
        {
            Copy(Pages, src, dst);
            Copy(Values, src, dst);
            Copy(Symbols, src, dst);
            Copy(Tags, src, dst);
        }

        private static void Copy<T>(Dictionary<int, T> values, int src, int dst)
        {
            if (values.TryGetValue(src, out var value))
            {
                values[dst] = value;
            }
            else
            {
                values.Remove(dst);
            }
        }
    }

    private static void ClearWritten(DecodedInsn ins, Registers regs)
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
                    regs.Clear(ins.Rd);
                }

                break;
            case Arm64Kind.LoadPair:
                if (ins.Rd != 31)
                {
                    regs.Clear(ins.Rd);
                }

                if (ins.Rt2 != 31)
                {
                    regs.Clear(ins.Rt2);
                }

                if (ins.WriteBack && ins.Rn != 31)
                {
                    regs.Clear(ins.Rn);
                }

                break;
        }
    }

    private bool TryApplyRegisters(Registers regs, DecodedInsn ins)
    {
        switch (ins.Kind)
        {
            case Arm64Kind.Adrp:
                regs.Pages[ins.Rd] = (ulong)ins.Immediate;
                regs.Values.Remove(ins.Rd);
                regs.Symbols.Remove(ins.Rd);
                regs.Tags.Remove(ins.Rd);
                return true;
            case Arm64Kind.AddImmediate:
                if (!ins.Is64 || !regs.Pages.TryGetValue(ins.Rn, out var page))
                {
                    return false;
                }

                regs.Values[ins.Rd] = page + (ulong)ins.Immediate;
                regs.Symbols.Remove(ins.Rd);
                regs.Tags.Remove(ins.Rd);
                return true;
            case Arm64Kind.Load:
            {
                if (!ins.Is64)
                {
                    return false;
                }

                ulong slot;
                if (ins.IsLiteral)
                {
                    slot = (ulong)ins.Immediate;
                }
                else if (regs.Pages.TryGetValue(ins.Rn, out var basePage))
                {
                    slot = basePage + (ulong)ins.Immediate;
                }
                else
                {
                    return false;
                }

                var (value, symbol) = Resolve(slot);
                regs.Values[ins.Rd] = value;
                if (symbol != null)
                {
                    regs.Symbols[ins.Rd] = symbol;
                }
                else
                {
                    regs.Symbols.Remove(ins.Rd);
                }

                regs.Tags.Remove(ins.Rd);
                return true;
            }
            case Arm64Kind.MovReg:
                regs.Copy(ins.Rn, ins.Rd);
                return true;
            default:
                return false;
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
}

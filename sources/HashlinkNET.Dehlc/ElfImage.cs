using System.Buffers.Binary;
using System.Text;

namespace HashlinkNET.Dehlc;

internal readonly record struct ElfSymbol(
    string Name,
    ulong Value,
    ulong Size,
    ushort SectionIndex,
    byte Type,
    byte Binding);

internal readonly record struct ElfRelocation(
    uint Type,
    uint SymbolIndex,
    long Addend);

/// <summary>
/// Minimal reader for 64-bit little-endian AArch64 ELF shared libraries: program headers,
/// section table, dynamic symbol table and RELA relocations. Only what Hashlink metadata
/// recovery needs is implemented.
/// </summary>
internal sealed class ElfImage
{
    private readonly record struct Segment(ulong VirtualAddress, ulong FileOffset, ulong FileSize, ulong MemorySize);

    private readonly byte[] _data;
    private readonly Segment[] _segments;
    private readonly Dictionary<string, ElfSymbol> _symbolsByName;
    private readonly Dictionary<ulong, ElfRelocation> _relocations;

    public IReadOnlyList<ElfSymbol> Symbols { get; }
    public IReadOnlyDictionary<string, ElfSymbol> SymbolsByName => _symbolsByName;
    public IReadOnlyDictionary<ulong, ElfRelocation> Relocations => _relocations;
    public ulong TextAddress { get; }
    public ulong TextFileOffset { get; }
    public ulong TextSize { get; }

    private ElfImage(
        byte[] data,
        Segment[] segments,
        IReadOnlyList<ElfSymbol> symbols,
        Dictionary<string, ElfSymbol> symbolsByName,
        Dictionary<ulong, ElfRelocation> relocations,
        ulong textAddress,
        ulong textFileOffset,
        ulong textSize)
    {
        _data = data;
        _segments = segments;
        Symbols = symbols;
        _symbolsByName = symbolsByName;
        _relocations = relocations;
        TextAddress = textAddress;
        TextFileOffset = textFileOffset;
        TextSize = textSize;
    }

    public static ElfImage Load(string path) => Load(File.ReadAllBytes(path));

    public static ElfImage Load(byte[] data)
    {
        if (data.Length < 0x40 ||
            data[0] != 0x7F || data[1] != (byte)'E' || data[2] != (byte)'L' || data[3] != (byte)'F')
            throw new InvalidDataException("Not an ELF file.");
        if (data[4] != 2)
            throw new InvalidDataException("Only 64-bit ELF files are supported.");
        if (data[5] != 1)
            throw new InvalidDataException("Only little-endian ELF files are supported.");
        if (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x12)) != 0xB7)
            throw new InvalidDataException("Only AArch64 ELF files are supported.");

        var phoff = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(0x20));
        var shoff = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(0x28));
        var phentsize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x36));
        var phnum = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x38));
        var shentsize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x3A));
        var shnum = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x3C));
        var shstrndx = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x3E));

        var segments = new List<Segment>();
        ulong dynOffset = 0, dynSize = 0;
        for (var i = 0; i < phnum; i++)
        {
            var off = checked((int)(phoff + (ulong)(i * phentsize)));
            var type = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(off));
            var fileOffset = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(off + 8));
            var vaddr = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(off + 16));
            var fileSize = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(off + 32));
            var memSize = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(off + 40));
            if (type == 1)
                segments.Add(new Segment(vaddr, fileOffset, fileSize, memSize));
            else if (type == 2)
            {
                dynOffset = fileOffset;
                dynSize = fileSize;
            }
        }

        // Section headers: only used to locate .text.
        ulong textAddr = 0, textOff = 0, textSize = 0;
        if (shoff != 0 && shnum != 0 && shstrndx < shnum && shentsize != 0)
        {
            var strHdr = checked((int)(shoff + (ulong)(shstrndx * shentsize)));
            var shstrOffset = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(strHdr + 24));
            for (var i = 0; i < shnum; i++)
            {
                var off = checked((int)(shoff + (ulong)(i * shentsize)));
                var nameOff = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(off));
                var name = ReadAsciiAt(data, (int)shstrOffset + (int)nameOff);
                if (name != ".text")
                    continue;
                textAddr = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(off + 16));
                textOff = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(off + 24));
                textSize = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(off + 32));
                break;
            }
        }

        // Dynamic section tags.
        var tags = new Dictionary<long, ulong>();
        for (ulong o = dynOffset; o + 16 <= dynOffset + dynSize; o += 16)
        {
            var tag = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(checked((int)o)));
            var val = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(checked((int)o) + 8));
            if (tag == 0)
                break;
            tags[tag] = val;
        }

        var segmentsArray = segments.ToArray();
        int? ToOffset(ulong vaddr)
        {
            foreach (var s in segmentsArray)
            {
                if (vaddr >= s.VirtualAddress && vaddr < s.VirtualAddress + s.FileSize)
                    return checked((int)(s.FileOffset + (vaddr - s.VirtualAddress)));
            }
            return null;
        }

        var symtab = ToOffset(tags[6]) ?? throw new InvalidDataException("No DT_SYMTAB.");
        var strtab = ToOffset(tags[5]) ?? throw new InvalidDataException("No DT_STRTAB.");
        if (!tags.TryGetValue(4, out var hashAddr) || ToOffset(hashAddr) is not int hashOff)
            throw new InvalidDataException("ELF has no DT_HASH; SysV hash symbol count is required.");
        var nsyms = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(hashOff + 4));

        var symbols = new List<ElfSymbol>(nsyms);
        var byName = new Dictionary<string, ElfSymbol>(StringComparer.Ordinal);
        for (var i = 0; i < nsyms; i++)
        {
            var o = symtab + i * 24;
            var name = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(o));
            var info = data[o + 4];
            var shndx = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o + 6));
            var value = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(o + 8));
            var size = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(o + 16));
            var symName = ReadAsciiAt(data, strtab + (int)name);
            var sym = new ElfSymbol(symName, value, size, shndx, (byte)(info & 0xF), (byte)(info >> 4));
            symbols.Add(sym);
            if (shndx != 0 && value != 0)
                byName.TryAdd(symName, sym);
        }

        var relocations = new Dictionary<ulong, ElfRelocation>();
        foreach (var (tag, sizeTag) in new[] { (7UL, 8UL), (23UL, 2UL) })
        {
            if (!tags.TryGetValue((long)tag, out var relaAddr) || !tags.TryGetValue((long)sizeTag, out var relaSize))
                continue;
            var ro = ToOffset(relaAddr) ?? throw new InvalidDataException("Bad RELA section address.");
            var count = (int)(relaSize / 24);
            for (var i = 0; i < count; i++)
            {
                var o = ro + i * 24;
                var rOffset = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(o));
                var rInfo = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(o + 8));
                var rAddend = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(o + 16));
                relocations[rOffset] = new ElfRelocation((uint)(rInfo & 0xFFFFFFFF), (uint)(rInfo >> 32), rAddend);
            }
        }

        return new ElfImage(data, segmentsArray, symbols, byName, relocations, textAddr, textOff, textSize);
    }

    private static string ReadAsciiAt(byte[] data, int offset)
    {
        var end = data.AsSpan(offset).IndexOf((byte)0);
        if (end < 0)
            end = data.Length - offset;
        return Encoding.ASCII.GetString(data, offset, end);
    }

    /// <summary>Translates a virtual address into a file offset; false for BSS (zero-filled memory).</summary>
    public bool TryGetOffset(ulong vaddr, out int offset)
    {
        foreach (var s in _segments)
        {
            if (vaddr >= s.VirtualAddress && vaddr < s.VirtualAddress + s.FileSize)
            {
                offset = checked((int)(s.FileOffset + (vaddr - s.VirtualAddress)));
                return true;
            }
        }
        offset = -1;
        return false;
    }

    public bool IsMapped(ulong vaddr)
    {
        foreach (var s in _segments)
        {
            if (vaddr >= s.VirtualAddress && vaddr < s.VirtualAddress + s.MemorySize)
                return true;
        }
        return false;
    }

    public uint ReadUInt32(ulong vaddr)
    {
        if (!TryGetOffset(vaddr, out var o) || o + 4 > _data.Length)
            return 0;
        return BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(o));
    }

    public ulong ReadUInt64(ulong vaddr)
    {
        if (!TryGetOffset(vaddr, out var o) || o + 8 > _data.Length)
            return 0;
        return BinaryPrimitives.ReadUInt64LittleEndian(_data.AsSpan(o));
    }

    /// <summary>Reads a UTF-16LE string literal at the given address (hlc emits USTR literals).</summary>
    public string? ReadUtf16(ulong vaddr)
    {
        if (vaddr == 0 || !TryGetOffset(vaddr, out var o))
            return null;
        var end = o;
        while (end + 1 < _data.Length && (_data[end] != 0 || _data[end + 1] != 0))
            end += 2;
        return Encoding.Unicode.GetString(_data, o, end - o);
    }

    /// <summary>Value of a pointer stored at slot, applying the dynamic relocation at that slot.</summary>
    public (ulong Value, string? Symbol) ResolvePointer(ulong slot, ulong raw)
    {
        if (!_relocations.TryGetValue(slot, out var rel))
            return (raw, null);
        if (rel.Type == 1027) // R_AARCH64_RELATIVE
            return (unchecked((ulong)rel.Addend), null);
        if (rel.SymbolIndex != 0 && rel.SymbolIndex < Symbols.Count)
        {
            var sym = Symbols[(int)rel.SymbolIndex];
            return (unchecked(sym.Value + (ulong)rel.Addend), sym.Name);
        }
        return (unchecked((ulong)rel.Addend), null);
    }
}

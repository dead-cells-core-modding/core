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
}

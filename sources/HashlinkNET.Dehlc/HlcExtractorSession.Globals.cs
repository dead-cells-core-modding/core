
namespace HashlinkNET.Dehlc;

internal sealed partial class HlcExtractorSession
{
    // ---------------------------------------------------------------- globals

    private List<ulong> DecodeRoots()
    {
        var fn = Need("hl_init_roots");
        var regs = new Registers();
        var roots = new List<ulong>();
        var end = fn.Value + fn.Size;
        for (var pc = fn.Value; pc + 4 <= end; pc += 4)
        {
            var ins = Arm64Decoder.Decode(ReadUInt32(pc), pc);
            if (TryApplyRegisters(regs, ins))
            {
                continue;
            }

            switch (ins.Kind)
            {
                case Arm64Kind.Bl:
                    if (PltSymbol((ulong)ins.Immediate) == "hl_add_root" && regs.Values.TryGetValue(0, out var gv))
                    {
                        roots.Add(gv);
                    }

                    regs.ClearCaller();
                    break;
                case Arm64Kind.Blr:
                    regs.ClearCaller();
                    break;
                case Arm64Kind.B:
                case Arm64Kind.Br:
                case Arm64Kind.Ret:
                    regs.ClearAll();
                    break;
                default:
                    ClearWritten(ins, regs);
                    break;
            }
        }
        return roots;
    }

    private Dictionary<string, ulong> DecodeEnumInit()
    {
        var fn = Need("fun$init");
        var regs = new Registers();
        var records = new Dictionary<string, ulong>(StringComparer.Ordinal);
        var end = fn.Value + fn.Size;
        for (var pc = fn.Value; pc + 4 <= end; pc += 4)
        {
            var ins = Arm64Decoder.Decode(ReadUInt32(pc), pc);
            if (TryApplyRegisters(regs, ins))
            {
                continue;
            }

            switch (ins.Kind)
            {
                case Arm64Kind.Store:
                    if (regs.Symbols.TryGetValue(ins.Rn, out var gsym) &&
                        gsym.StartsWith("g$", StringComparison.Ordinal) &&
                        regs.Tags.TryGetValue(ins.Rd, out var storedType))
                    {
                        records[gsym] = storedType;
                    }

                    break;
                case Arm64Kind.Bl:
                {
                    ulong? castT = null;
                    if (PltSymbol((ulong)ins.Immediate) == "hl_dyn_castp" &&
                        regs.Values.TryGetValue(2, out var target))
                    {
                        castT = target;
                    }

                    regs.ClearCaller();
                    if (castT != null)
                    {
                        regs.Tags[0] = castT.Value;
                    }

                    break;
                }
                case Arm64Kind.Blr:
                case Arm64Kind.B:
                case Arm64Kind.Br:
                case Arm64Kind.Ret:
                    regs.ClearCaller();
                    break;
                default:
                    ClearWritten(ins, regs);
                    break;
            }
        }
        return records;
    }

    private List<int> DecodeGlobals()
    {
        var roots = DecodeRoots();
        var globalsSym = _symbols
            .Where(s => !s.SectionLink.IsEmpty && s.Value != 0 && s.Name.Value.StartsWith("g$", StringComparison.Ordinal))
            .ToList();
        var gByAddr = new Dictionary<ulong, string>();
        foreach (var s in globalsSym)
        {
            gByAddr.TryAdd(s.Value, s.Name.Value);
        }

        var rootAddrs = new List<ulong>();
        var rootSet = new HashSet<ulong>();
        foreach (var addr in roots)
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
        foreach (var (gsym, taddr) in DecodeEnumInit())
        {
            if (_addrToIdx.TryGetValue(taddr, out var ti) && _types[ti].Kind is 11 or 18 or 21)
            {
                enumInit[gsym] = ti;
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

        int GlobalType(ulong gaddr, string? gsym)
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
                            return c.Value;
                        }

                        if (_types[o].Kind is 11 or 21)
                        {
                            return o;
                        }
                    }
                }
                foreach (var o in owners.OrderBy(x => x))
                {
                    var c = Companion(o);
                    if (c != null)
                    {
                        return c.Value;
                    }
                }
                foreach (var o in owners.OrderBy(x => x))
                {
                    if (_types[o].Kind is 11 or 21)
                    {
                        return o;
                    }
                }
            }
            if (gsym != null)
            {
                if (enumInit.TryGetValue(gsym, out var ei))
                {
                    return ei;
                }

                if (enumCtorGlobals.TryGetValue(gsym, out var ec))
                {
                    return ec;
                }

                if (nameCompanionSingle.TryGetValue(gsym, out var nc))
                {
                    return nc;
                }

                if (special.TryGetValue(gsym, out var sp))
                {
                    return sp;
                }
            }
            return -1;
        }

        foreach (var t in _types)
        {
            t.GlobalValue = 0;
        }

        var globals = new List<int>(rootAddrs.Count + unrooted.Count);
        var indexOfAddr = new Dictionary<ulong, int>();
        foreach (var a in rootAddrs)
        {
            var gsym = gByAddr.GetValueOrDefault(a);
            indexOfAddr[a] = globals.Count;
            globals.Add(GlobalType(a, gsym));
            _globalAddresses.Add(a);
        }
        foreach (var s in unrooted)
        {
            indexOfAddr[s.Value] = globals.Count;
            globals.Add(GlobalType(s.Value, s.Name.Value));
            _globalAddresses.Add(s.Value);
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
        var unknown = globals.Count(t => t < 0);
        Log($"globals: {globals.Count}, enum-init: {enumInit.Count}, unknown: {unknown}");
        return globals;
    }
}

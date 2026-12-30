
namespace HashlinkNET.Dehlc;

internal sealed partial class HlcExtractorSession
{
    // ---------------------------------------------------------------- type graph

    private int GetIdx(ulong addr)
    {
        if (addr == 0)
        {
            return -1;
        }

        if (!IsMapped(addr) || ReadUInt32(addr) > 23)
        {
            _badRefCount++;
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
            _functionPtrs.Add(f.Value);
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
                Type = f.Type
            });
        }
        return natives;
    }
}

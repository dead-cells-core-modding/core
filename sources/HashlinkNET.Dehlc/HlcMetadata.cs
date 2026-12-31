using HashlinkNET.Bytecode;

namespace HashlinkNET.Dehlc;

internal sealed class HlcTypeInfo
{
    public int Kind;
    public string? Symbol;
    public string? Name;
    public int Super = -1;
    public List<(string Name, int Type)> Fields = new();
    public List<(string Name, int FIndex, int PIndex)> Protos = new();
    public List<(int FieldIndex, int FunctionIndex)> Bindings = new();
    public int[] Args = Array.Empty<int>();
    public int Ret = -1;
    public List<(string Name, int[] Params)> Constructs = new();
    public int Param = -1;
    public int GlobalValue;
}

internal sealed class HlcFunctionInfo
{
    public int Index;
    public string Name = "";
    public int Type;
}

internal sealed class HlcNativeInfo
{
    public string Lib = "";
    public string Name = "";
    public int FIndex;
    public int Type;
}

/// <summary>Recovered metadata, convertible to a synthetic <see cref="HlCode"/> (HLB v4).</summary>
internal sealed class HlcMetadata
{
    public List<HlcTypeInfo> Types { get; set; } = new();
    public List<HlcFunctionInfo> Functions { get; set; } = new();
    public List<HlcNativeInfo> Natives { get; set; } = new();
    public List<int> Globals { get; set; } = new();
    public List<ulong> TypeGOTSlots { get; set; } = new();
    public List<ulong> GlobalGOTSlots { get; set; } = new();
    public List<ulong> GlobalAddresses { get; set; } = new();
    public List<ulong> GlobalAbsAddresses { get; set; } = new();
    public List<ulong> GlobalAbsSlots { get; set; } = new();
    public List<ulong> FunctionPtrs { get; set; } = new();

    /// <summary>
    /// Renames anonymous arrow-function context enums so the current HlCode compiler
    /// does not try to resolve closure usage data that metadata-only files cannot carry.
    /// </summary>
    public void NormalizeAnonymousEnums()
    {
        for (var i = 0; i < Types.Count; i++)
        {
            if (Types[i].Kind == (int)HlTypeKind.Enum && string.IsNullOrEmpty(Types[i].Name))
            {
                Types[i].Name = "UnnamedEnum" + i;
            }
        }
    }

    public HlCode ToHlCode() => ToHlCode(out _);

    public HlCode ToHlCode( out int[] typeIdMap )
    {
        var nativeIndexes = Natives.Select(n => n.FIndex).ToHashSet();
        var code = new HlCode
        {
            Version = 4,
            Entrypoint = 0,
            HasDebug = false,
            Types = new List<HlType>(Types.Count),
            Functions = new List<HlFunction>(Functions.Count - Natives.Count),
            FunctionIndexes = new int[Functions.Count],
            Strings = new List<string>()
        };

        // The ELF exports primitive, array and dynobj types under both their hlt_*
        // symbols and the t$_* aliases. Keep one entry per aliasable kind and remap
        // every reference to it; duplicate entries otherwise bind the same proxy type
        // twice (primitives, arrays and dynobjs all share a single managed proxy type).
        var typeIdMapLocal = new int[Types.Count];
        var canonicalTypeIds = new int[(int)HlTypeKind.Last];
        Array.Fill(canonicalTypeIds, -1);
        var keptTypes = new List<HlcTypeInfo>(Types.Count);
        for (var i = 0; i < Types.Count; i++)
        {
            var t = Types[i];
            var aliasable = t.Kind <= (int)HlTypeKind.Dyn ||
                t.Kind == (int)HlTypeKind.Array || t.Kind == (int)HlTypeKind.DynObj;
            if (aliasable && canonicalTypeIds[t.Kind] >= 0)
            {
                typeIdMapLocal[i] = canonicalTypeIds[t.Kind];
                continue;
            }

            typeIdMapLocal[i] = keptTypes.Count;
            if (aliasable)
            {
                canonicalTypeIds[t.Kind] = keptTypes.Count;
            }
            keptTypes.Add(t);
        }

        foreach (var t in keptTypes)
        {
            code.Types.Add(new HlType((HlTypeKind)t.Kind));
        }

        HlTypeRef R(int index)
        {
            if (index < 0 || index >= Types.Count)
            {
                throw new InvalidDataException($"Invalid type reference {index}.");
            }

            return code.GetHlTypeRef(typeIdMapLocal[index]);
        }

        for (var i = 0; i < keptTypes.Count; i++)
        {
            var t = keptTypes[i];
            var kind = (HlTypeKind)t.Kind;
            HlType nt;
            switch (kind)
            {
                case HlTypeKind.Fun:
                case HlTypeKind.Method:
                {
                    var args = t.Args.Select(R).ToArray();
                    nt = new HlTypeWithFun(kind, new HlTypeFun(args, R(t.Ret)));
                    break;
                }
                case HlTypeKind.Obj:
                case HlTypeKind.Struct:
                {
                    var fields = t.Fields.Select((f, j) => new HlObjField(f.Name, R(f.Type), j)).ToArray();
                    var protos = t.Protos.Select(p => new HlObjProto(p.Name, p.FIndex, p.PIndex)).ToArray();
                    var bindings = t.Bindings
                        .Select(b => new HlTypeObj.BindingData(b.FieldIndex, b.FunctionIndex)).ToArray();
                    var obj = new HlTypeObj(
                        t.Name ?? string.Empty,
                        t.Super >= 0 ? R(t.Super) : null,
                        fields,
                        protos,
                        bindings,
                        t.GlobalValue);
                    nt = new HlTypeWithObj(kind, obj);
                    break;
                }
                case HlTypeKind.Ref:
                case HlTypeKind.Null:
                case HlTypeKind.Packed:
                    nt = new HlTypeWithType(kind, R(t.Param));
                    break;
                case HlTypeKind.Virtual:
                {
                    var fields = t.Fields.Select((f, j) => new HlObjField(f.Name, R(f.Type), j)).ToArray();
                    nt = new HlTypeWithVirtual(kind, new HlTypeVirtual(fields));
                    break;
                }
                case HlTypeKind.Abstract:
                    nt = new HlTypeWithAbsName(kind, t.Name ?? string.Empty);
                    break;
                case HlTypeKind.Enum:
                {
                    var constructs = t.Constructs
                        .Select(c => new HlEnumConstruct(c.Name, c.Params.Select(R).ToArray(), new int[c.Params.Length]))
                        .ToArray();
                    nt = new HlTypeWithEnum(kind, new HlTypeEnum(t.Name ?? string.Empty, constructs, t.GlobalValue));
                    break;
                }
                default:
                    nt = new HlType(kind);
                    break;
            }
            nt.TypeIndex = i;
            code.Types[i] = nt;
        }

        foreach (var f in Functions)
        {
            if (nativeIndexes.Contains(f.Index))
            {
                continue;
            }

            var ft = Types[f.Type];
            var locals = new HlTypeRef[ft.Args.Length + 1];
            for (var i = 0; i < ft.Args.Length; i++)
            {
                locals[i] = R(ft.Args[i]);
            }

            // The last register is a dedicated return slot typed like the function
            // return type (void included), so Ret has the correct register type.
            locals[^1] = R(ft.Ret);
            code.Functions.Add(new HlFunction(f.Index, R(f.Type), locals,
                [new HlOpcode(HlOpcodeKind.Ret, ft.Args.Length)]));
            code.FunctionIndexes[f.Index] = code.Functions.Count - 1;
        }

        var functionCount = code.Functions.Count;
        foreach (var n in Natives)
        {
            code.Natives.Add(new HlNative(n.Lib, n.Name, R(n.Type), n.FIndex));
            code.FunctionIndexes[n.FIndex] = functionCount + code.Natives.Count - 1;
        }

        foreach (var globalType in Globals)
        {
            code.Globals.Add(R(globalType));
        }

        typeIdMap = typeIdMapLocal;
        return code;
    }
}

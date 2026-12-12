using System.Text;

namespace HashlinkNET.Bytecode;

public enum HlTypeKind
{
    Void = 0,
    UI8 = 1,
    UI16 = 2,
    I32 = 3,
    I64 = 4,
    F32 = 5,
    F64 = 6,
    Bool = 7,
    Bytes = 8,
    Dyn = 9,
    Fun = 10,
    Obj = 11,
    Array = 12,
    Type = 13,
    Ref = 14,
    Virtual = 15,
    DynObj = 16,
    Abstract = 17,
    Enum = 18,
    Null = 19,
    Method = 20,
    Struct = 21,
    Packed = 22,
    Guid = 23,

    Last = 24,
}

/// <summary>
///     A HashLink type.
/// </summary>
public class HlType
{
    /// <summary>
    ///     The kind of type.
    /// </summary>
    public HlTypeKind Kind { get; set; }
    /// <summary>
    ///     The index of type.
    /// </summary>
    public int TypeIndex { get; set; }
    public virtual string GetShortName()
    {
        return Kind.ToString();
    }

    public override string ToString()
    {
        return GetShortName();
    }

    public HlType( HlTypeKind kind )
    {
        Kind = kind;
    }
}

/// <summary>
///     A HashLink abstract type, which consists of a
///     <see cref="AbstractName"/>.
/// </summary>
public sealed class HlTypeWithAbsName : HlType, IHlNamedType
{
    /// <summary>
    ///     The name of the abstract.
    /// </summary>
    public string AbstractName { get; set; }

    public string Name => AbstractName;

    public HlTypeWithAbsName( HlTypeKind kind, string abstractName ) : base(kind)
    {
        AbstractName = abstractName;
    }
}

/// <summary>
///     The description of a function.
/// </summary>
public class HlTypeFun
{
    /// <summary>
    ///     The arguments of the function.
    /// </summary>
    public HlTypeRef[] Arguments { get; set; }

    /// <summary>
    ///     The return type of the function.
    /// </summary>
    public HlTypeRef ReturnType { get; set; }

    public HlTypeFun( HlTypeRef[] arguments, HlTypeRef returnType )
    {
        Arguments = arguments;
        ReturnType = returnType;
    }

    /// <summary>
    ///     The <see cref="HlTypeWithFun"/> that owns this description, if known.
    /// </summary>
    public HlTypeWithFun? Owner { get; internal set; }
}

/// <summary>
///     A HashLink type which describes a function.
/// </summary>
public sealed class HlTypeWithFun : HlType
{
    /// <summary>
    ///     The function description.
    /// </summary>
    public HlTypeFun FunctionDescription { get; set; }

    public override string GetShortName()
    {
        var sb = new StringBuilder();
        sb.Append("Fun_");
        sb.Append(FunctionDescription.ReturnType.Value.GetShortName());
        foreach (var v in FunctionDescription.Arguments)
        {
            sb.Append('_');
            sb.Append(v.Value.GetShortName());
        }
        return sb.ToString();
    }
    public HlTypeWithFun( HlTypeKind kind, HlTypeFun functionDescription ) : base(kind)
    {
        FunctionDescription = functionDescription;
        functionDescription.Owner = this;
    }
}

public class HlObjField
{
    public string Name { get; set; }

    public HlTypeRef Type { get; set; }
    public int Index { get; set; }

    /// <summary>
    ///     The object type that declares this field, if known.
    /// </summary>
    public HlTypeObj? Obj { get; internal set; }

    public HlObjField( string name, HlTypeRef type, int index )
    {
        Name = name;
        Type = type;
        Index = index;
    }
}

public class HlObjProto
{
    public string Name { get; set; }

    public int FIndex { get; set; }

    public int PIndex { get; set; }

    /// <summary>
    ///     The object type that declares this prototype, if known.
    /// </summary>
    public HlTypeObj? Obj { get; internal set; }

    public HlObjProto( string name, int fIndex, int pIndex )
    {
        Name = name;
        FIndex = fIndex;
        PIndex = pIndex;
    }
}

/// <summary>
///     A description of an object (comparable to a class).
/// </summary>
public class HlTypeObj
{
    /// <summary>
    ///     The name of the object.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    ///     The type being inherited, if applicable.
    /// </summary>
    public HlTypeRef? Super { get; set; }

    /// <summary>
    ///     The fields of the object.
    /// </summary>
    public HlObjField[] Fields { get; set; }

    /// <summary>
    ///     The prototypes of the object.
    /// </summary>
    public HlObjProto[] Protos { get; set; }

    public record struct BindingData( int FieldIndex, int FunctionIndex );

    public BindingData[] Bindings { get; set; }

    public int GlobalValue { get; set; }

    /// <summary>
    ///     The <see cref="HlTypeWithObj"/> that owns this object description, if known.
    /// </summary>
    public HlTypeWithObj? Owner { get; internal set; }

    public HlTypeObj( string name, HlTypeRef? super, HlObjField[] fields,
        HlObjProto[] protos,
        BindingData[] bindings, int globalValue )
    {
        Name = name;
        Super = super;
        Fields = fields;
        Protos = protos;
        Bindings = bindings;
        GlobalValue = globalValue;
    }

    /// <summary>
    ///     Gets the total number of fields, including inherited fields.
    /// </summary>
    public int TotalFieldCount {
        get {
            var count = Fields.Length;
            if (Super?.Value is HlTypeWithObj super)
            {
                count += super.Obj.TotalFieldCount;
            }
            return count;
        }
    }

    /// <summary>
    ///     Finds a field by its flattened index (base fields first), matching
    ///     <c>hl_obj_field_fetch</c>.
    /// </summary>
    /// <param name="fieldIndex">The flattened field index.</param>
    /// <returns>The field, or <see langword="null"/> when the index is out of range.</returns>
    public HlObjField? FindField( int fieldIndex )
    {
        if (fieldIndex < 0)
        {
            return null;
        }

        var super = Super?.Value as HlTypeWithObj;
        var baseCount = super?.Obj.TotalFieldCount ?? 0;
        if (fieldIndex < baseCount)
        {
            return super?.Obj.FindField(fieldIndex);
        }

        var index = fieldIndex - baseCount;
        return index < Fields.Length ? Fields[index] : null;
    }

    /// <summary>
    ///     Finds the flattened index of a field, searching inherited fields too.
    /// </summary>
    /// <param name="field">The field to find.</param>
    /// <returns>The flattened field index, or <c>-1</c> when the field is not found.</returns>
    public int FindFieldIndex( HlObjField field )
    {
        var super = Super?.Value as HlTypeWithObj;
        var baseCount = super?.Obj.TotalFieldCount ?? 0;

        for (var i = 0; i < Fields.Length; i++)
        {
            if (ReferenceEquals(Fields[i], field))
            {
                return baseCount + i;
            }
        }

        return super?.Obj.FindFieldIndex(field) ?? -1;
    }

    /// <summary>
    ///     Finds a prototype by its <c>pindex</c>, searching inherited prototypes too.
    /// </summary>
    /// <param name="pIndex">The prototype index.</param>
    /// <returns>The prototype, or <see langword="null"/> when not found.</returns>
    public HlObjProto? FindProto( int pIndex )
    {
        foreach (var proto in Protos)
        {
            if (proto.PIndex == pIndex)
            {
                return proto;
            }
        }

        return Super?.Value is HlTypeWithObj super ? super.Obj.FindProto(pIndex) : null;
    }

    /// <summary>
    ///     Finds a prototype by name, searching inherited prototypes too.
    /// </summary>
    /// <param name="name">The prototype name.</param>
    /// <returns>The prototype, or <see langword="null"/> when not found.</returns>
    public HlObjProto? FindProto( string name )
    {
        foreach (var proto in Protos)
        {
            if (proto.Name == name)
            {
                return proto;
            }
        }

        return Super?.Value is HlTypeWithObj super ? super.Obj.FindProto(name) : null;
    }
}

/// <summary>
///     A HashLink type which describes an object (comparable to a class).
/// </summary>
public sealed class HlTypeWithObj : HlType, IHlNamedType
{
    /// <summary>
    ///     The object description.
    /// </summary>
    public HlTypeObj Obj { get; set; }

    public string Name => Obj.Name;

    public override string ToString()
    {
        return Name;
    }

    public override string GetShortName()
    {
        var lastDot = Obj.Name.LastIndexOf('.');
        if (lastDot < 0)
        {
            return Obj.Name;
        }
        return Obj.Name[(lastDot + 1)..];
    }

    public HlTypeWithObj( HlTypeKind kind, HlTypeObj obj ) : base(kind)
    {
        Obj = obj;
        obj.Owner = this;
    }
}

public class HlEnumConstruct
{
    public string Name { get; set; }

    public HlTypeRef[] Params { get; set; }

    /// <summary>
    ///     The names of the parameters, if present. Only available in bytecode
    ///     version 7 and later; entries may be <see langword="null"/> when the
    ///     compiler omitted a name.
    /// </summary>
    public string?[] ParameterNames { get; set; }

    public int[] Offsets { get; set; }

    public HlEnumConstruct( string name, HlTypeRef[] @params, int[] offsets, string?[]? parameterNames = null )
    {
        Name = name;
        Params = @params;
        Offsets = offsets;
        ParameterNames = parameterNames ?? new string?[@params.Length];
    }
}

public class HlTypeEnum
{
    public string Name { get; set; }

    public HlEnumConstruct[] Constructs { get; set; }

    public int GlobalValue { get; set; }

    public HlTypeEnum( string name, HlEnumConstruct[] constructs, int globalValue )
    {
        Name = name;
        Constructs = constructs;
        GlobalValue = globalValue;
    }

    /// <summary>
    ///     The <see cref="HlTypeWithEnum"/> that owns this enum description, if known.
    /// </summary>
    public HlTypeWithEnum? Owner { get; internal set; }
}

public sealed class HlTypeWithEnum : HlType, IHlNamedType
{
    public HlTypeEnum Enum { get; set; }

    public string Name => Enum.Name;

    public HlTypeWithEnum( HlTypeKind kind, HlTypeEnum @enum ) : base(kind)
    {
        Enum = @enum;
        @enum.Owner = this;
    }
}

public class HlTypeVirtual
{
    public HlObjField[] Fields { get; set; }

    public HlTypeVirtual( HlObjField[] fields )
    {
        Fields = fields;
    }

    /// <summary>
    ///     The <see cref="HlTypeWithVirtual"/> that owns this virtual description, if known.
    /// </summary>
    public HlTypeWithVirtual? Owner { get; internal set; }
}

public sealed class HlTypeWithVirtual : HlType
{
    private void AppendName( StringBuilder sb, HashSet<HlType> looked )
    {
        if (!looked.Add(this))
        {
            sb.Append("__Loop_Ref__");
            return;
        }
        sb.Append($"_virtual_");
        foreach (var v in Virtual.Fields)
        {
            sb.Append(v.Name);
            sb.Append('_');
            if (v.Type.Value is HlTypeWithVirtual virt)
            {
                virt.AppendName(sb, looked);
            }
            else
            {
                sb.Append(v.Type.Value);
            }
            sb.Append('_');
        }
    }
    public override string ToString()
    {
        var sb = new StringBuilder();
        AppendName(sb, []);
        return sb.ToString();
    }
    public HlTypeVirtual Virtual { get; set; }

    public HlTypeWithVirtual( HlTypeKind kind, HlTypeVirtual @virtual ) : base(kind)
    {
        Virtual = @virtual;
        @virtual.Owner = this;
    }
}

public sealed class HlTypeWithType : HlType
{
    public HlTypeRef Type { get; set; }

    public HlTypeWithType( HlTypeKind kind, HlTypeRef type ) : base(kind)
    {
        Type = type;
    }
}

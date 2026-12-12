namespace HashlinkNET.Bytecode.Editing;

/// <summary>
///     An operand of an <see cref="HlInstruction"/>, analogous to a Mono.Cecil
///     instruction operand. The semantic <see cref="Kind"/> determines how
///     <see cref="Value"/> is interpreted.
/// </summary>
public sealed class HlOperand
{
    internal HlOperand( HlOperandKind kind, object? value, int rawIndex = 0 )
    {
        Kind = kind;
        Value = value;
        RawIndex = rawIndex;
    }

    /// <summary>
    ///     Gets the semantic kind of the operand.
    /// </summary>
    public HlOperandKind Kind { get; }

    /// <summary>
    ///     Gets or sets the resolved value:
    ///     <list type="bullet">
    ///         <item><see cref="HlOperandKind.Register"/>, <see cref="HlOperandKind.Immediate"/>: an <see cref="int"/>.</item>
    ///         <item><see cref="HlOperandKind.Type"/>: an <see cref="HlType"/>.</item>
    ///         <item><see cref="HlOperandKind.Field"/>: an <see cref="HlObjField"/>.</item>
    ///         <item><see cref="HlOperandKind.Proto"/>: an <see cref="HlObjProto"/>.</item>
    ///         <item><see cref="HlOperandKind.Function"/>: an <see cref="HlFunction"/>.</item>
    ///         <item><see cref="HlOperandKind.Global"/>: an <see cref="int"/> global index.</item>
    ///         <item><see cref="HlOperandKind.IntConstant"/>: an <see cref="int"/>.</item>
    ///         <item><see cref="HlOperandKind.FloatConstant"/>: a <see cref="double"/>.</item>
    ///         <item><see cref="HlOperandKind.StringConstant"/>: a <see cref="string"/>.</item>
    ///         <item><see cref="HlOperandKind.Offset"/>: an <see cref="HlInstruction"/> target (or <see langword="null"/> for the end).</item>
    ///     </list>
    /// </summary>
    public object? Value { get; set; }

    /// <summary>
    ///     Gets or sets the raw operand value, used as a fallback when
    ///     <see cref="Value"/> could not be resolved.
    /// </summary>
    public int RawIndex { get; set; }

    /// <summary>
    ///     Gets or sets the branch target when <see cref="Kind"/> is
    ///     <see cref="HlOperandKind.Offset"/>. <see langword="null"/> means the end of
    ///     the body.
    /// </summary>
    public HlInstruction? Target {
        get => Kind == HlOperandKind.Offset ? Value as HlInstruction : null;
        set => Value = value;
    }

    /// <summary>Creates a register operand.</summary>
    public static HlOperand Register( int register ) => new(HlOperandKind.Register, register, register);
    /// <summary>Creates an immediate operand.</summary>
    public static HlOperand Immediate( int value ) => new(HlOperandKind.Immediate, value, value);
    /// <summary>Creates a type operand.</summary>
    public static HlOperand Type( HlType type ) => new(HlOperandKind.Type, type);
    /// <summary>Creates a field operand.</summary>
    public static HlOperand Field( HlObjField field ) => new(HlOperandKind.Field, field);
    /// <summary>Creates a function operand.</summary>
    public static HlOperand Function( HlFunction function ) => new(HlOperandKind.Function, function);
    /// <summary>Creates a prototype (method) operand.</summary>
    public static HlOperand Proto( HlObjProto proto ) => new(HlOperandKind.Proto, proto, proto.PIndex);
    /// <summary>Creates a global operand.</summary>
    public static HlOperand Global( int index ) => new(HlOperandKind.Global, index, index);
    /// <summary>Creates an integer-constant operand.</summary>
    public static HlOperand IntConstant( int value ) => new(HlOperandKind.IntConstant, value);
    /// <summary>Creates a floating-point-constant operand.</summary>
    public static HlOperand FloatConstant( double value ) => new(HlOperandKind.FloatConstant, value);
    /// <summary>Creates a string-constant operand.</summary>
    public static HlOperand StringConstant( string value ) => new(HlOperandKind.StringConstant, value);
    /// <summary>Creates a byte-constant operand.</summary>
    public static HlOperand BytesConstant( int index ) => new(HlOperandKind.BytesConstant, index, index);
    /// <summary>Creates an enum-field operand.</summary>
    public static HlOperand EnumField( int index ) => new(HlOperandKind.EnumField, index, index);
    /// <summary>Creates a variable-count operand.</summary>
    public static HlOperand VariableCount( int count ) => new(HlOperandKind.VariableCount, count, count);
    /// <summary>Creates a branch-target operand.</summary>
    public static HlOperand TargetOperand( HlInstruction? target ) => new(HlOperandKind.Offset, target);

    /// <inheritdoc/>
    public override string ToString()
    {
        return Value?.ToString() ?? RawIndex.ToString();
    }
}

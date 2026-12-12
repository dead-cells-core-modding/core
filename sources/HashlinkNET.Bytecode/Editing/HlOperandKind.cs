namespace HashlinkNET.Bytecode.Editing;

/// <summary>
///     The semantic kind of an operand in an <see cref="HlInstruction"/>, derived
///     from <see cref="OpCodeParser.HlOpCode.PayloadKind"/>.
/// </summary>
public enum HlOperandKind
{
    /// <summary>No specific meaning.</summary>
    None,
    /// <summary>A register index.</summary>
    Register,
    /// <summary>A type index resolved to an <see cref="HlType"/>.</summary>
    Type,
    /// <summary>A function index resolved to an <see cref="HlFunction"/>.</summary>
    Function,
    /// <summary>A field index resolved to an <see cref="HlObjField"/>.</summary>
    Field,
    /// <summary>A prototype (method) index.</summary>
    Proto,
    /// <summary>A global variable index resolved to an <see cref="HlTypeRef"/>.</summary>
    Global,
    /// <summary>An integer constant index resolved to its value.</summary>
    IntConstant,
    /// <summary>A floating-point constant index resolved to its value.</summary>
    FloatConstant,
    /// <summary>A string constant index resolved to its value.</summary>
    StringConstant,
    /// <summary>A byte constant index.</summary>
    BytesConstant,
    /// <summary>An enum field index.</summary>
    EnumField,
    /// <summary>An immediate value.</summary>
    Immediate,
    /// <summary>A variable operand count.</summary>
    VariableCount,
    /// <summary>A branch target.</summary>
    Offset,
}

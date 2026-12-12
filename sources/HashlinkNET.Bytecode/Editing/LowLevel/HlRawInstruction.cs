namespace HashlinkNET.Bytecode.Editing.LowLevel;

/// <summary>
///     A raw, editable Hashlink instruction. Operands are raw integers (register
///     indices, constant indices, ...) and branch operands are
///     <see cref="HlRawLabel"/> references.
/// </summary>
public sealed class HlRawInstruction
{
    /// <summary>
    ///     The opcode kind.
    /// </summary>
    public HlOpcodeKind Kind { get; set; }

    /// <summary>
    ///     The editable raw operands of the instruction.
    /// </summary>
    public List<HlRawOperand> Operands { get; }

    /// <summary>
    ///     Initializes a new instruction.
    /// </summary>
    /// <param name="kind">The opcode kind.</param>
    /// <param name="operands">The operands of the instruction.</param>
    public HlRawInstruction( HlOpcodeKind kind, params HlRawOperand[] operands )
    {
        Kind = kind;
        Operands = [.. operands];
    }

    /// <summary>
    ///     Gets the number of operands.
    /// </summary>
    public int OperandCount => Operands.Count;

    /// <summary>
    ///     Gets or sets the operand at the specified index.
    /// </summary>
    /// <param name="index">The operand index.</param>
    public HlRawOperand this[int index] {
        get => Operands[index];
        set => Operands[index] = value;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Operands.Count == 0
            ? Kind.ToString()
            : $"{Kind} {string.Join(", ", Operands)}";
    }
}

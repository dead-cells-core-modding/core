namespace HashlinkNET.Bytecode.Editing;

/// <summary>
///     A single editable Hashlink instruction, analogous to a Mono.Cecil
///     <c>Instruction</c>. It has an opcode <see cref="Kind"/>, a list of
///     <see cref="Operands"/> with resolved semantic values, and a branch
///     <see cref="Offset"/> computed when the body is applied.
/// </summary>
public sealed class HlInstruction
{
    /// <summary>
    ///     Initializes a new empty instruction.
    /// </summary>
    /// <param name="kind">The opcode kind.</param>
    public HlInstruction( HlOpcodeKind kind )
    {
        Kind = kind;
    }

    /// <summary>
    ///     Initializes a new instruction with operands.
    /// </summary>
    /// <param name="kind">The opcode kind.</param>
    /// <param name="operands">The operands of the instruction.</param>
    public HlInstruction( HlOpcodeKind kind, params HlOperand[] operands )
    {
        Kind = kind;
        Operands = [.. operands];
    }

    /// <summary>
    ///     Gets or sets the opcode kind.
    /// </summary>
    public HlOpcodeKind Kind { get; set; }

    /// <summary>
    ///     Gets the operands of the instruction.
    /// </summary>
    public List<HlOperand> Operands { get; } = [];

    /// <summary>
    ///     Gets the opcode offset of this instruction, assigned after the body has
    ///     been written back. <c>-1</c> until then.
    /// </summary>
    public int Offset { get; internal set; } = -1;

    /// <inheritdoc/>
    public override string ToString()
    {
        return Operands.Count == 0
            ? Kind.ToString()
            : $"{Kind} {string.Join(", ", Operands)}";
    }
}

namespace HashlinkNET.Bytecode.Editing.LowLevel;

/// <summary>
///     A raw operand of an <see cref="HlRawInstruction"/>. An operand is either a
///     plain integer value (register index, constant index, immediate, ...) or a
///     branch target <see cref="HlRawLabel"/>.
/// </summary>
public readonly struct HlRawOperand
{
    /// <summary>
    ///     The integer value of the operand. Unused when <see cref="IsLabel"/> is
    ///     <see langword="true"/>.
    /// </summary>
    public int Value { get; }

    /// <summary>
    ///     The branch target of the operand, if it is a label operand.
    /// </summary>
    public HlRawLabel? Label { get; }

    /// <summary>
    ///     Gets a value indicating whether this operand is a branch target.
    /// </summary>
    public bool IsLabel => Label is not null;

    /// <summary>
    ///     Initializes a new integer operand.
    /// </summary>
    /// <param name="value">The operand value.</param>
    public HlRawOperand( int value )
    {
        Value = value;
        Label = null;
    }

    /// <summary>
    ///     Initializes a new label operand.
    /// </summary>
    /// <param name="label">The branch target.</param>
    public HlRawOperand( HlRawLabel label )
    {
        Value = 0;
        Label = label;
    }

    /// <summary>
    ///     Converts an integer into an <see cref="HlRawOperand"/>.
    /// </summary>
    /// <param name="value">The operand value.</param>
    public static implicit operator HlRawOperand( int value ) => new(value);

    /// <summary>
    ///     Converts a label into an <see cref="HlRawOperand"/>.
    /// </summary>
    /// <param name="label">The branch target.</param>
    public static implicit operator HlRawOperand( HlRawLabel label ) => new(label);

    /// <inheritdoc/>
    public override string ToString()
    {
        return Label is not null ? "<label>" : Value.ToString();
    }
}

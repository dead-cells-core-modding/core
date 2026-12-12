namespace HashlinkNET.Bytecode.Editing.LowLevel;

/// <summary>
///     A raw branch label used by <see cref="HlRawInstruction"/>. The label points
///     at the instruction that follows the marked position; a <see langword="null"/>
///     target represents the end of the function body.
/// </summary>
public sealed class HlRawLabel
{
    /// <summary>
    ///     The instruction the label points at, or <see langword="null"/> to mark
    ///     the end of the function body.
    /// </summary>
    public HlRawInstruction? Target { get; set; }

    /// <summary>
    ///     Initializes a new instance of the <see cref="HlRawLabel"/> class.
    /// </summary>
    /// <param name="target">The instruction the label points at.</param>
    public HlRawLabel( HlRawInstruction? target = null )
    {
        Target = target;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Target is null ? "<end>" : "<label>";
    }
}

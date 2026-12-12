namespace HashlinkNET.Bytecode.Editing;

/// <summary>
///     Where a cursor lands after a successful navigation.
/// </summary>
public enum MoveType
{
    /// <summary>Point at the matched instruction.</summary>
    Before,
    /// <summary>Point right after the matched instruction.</summary>
    After,
}

/// <summary>
///     A MonoMod <c>ILCursor</c>-style cursor over a list of
///     <see cref="HlInstruction"/> values. It supports navigation with predicates and
///     emitting/removing instructions relative to the current position. Branch
///     targets are <see cref="HlInstruction"/> references, so inserting or removing
///     instructions does not require fixups; call
///     <see cref="HlFunctionPatcher.Apply"/> to write the body back.
/// </summary>
public sealed class HlCursor
{
    private readonly IList<HlInstruction> instructions;
    private int index;

    /// <summary>
    ///     Initializes a cursor placed before the first instruction.
    /// </summary>
    /// <param name="instructions">The instruction list to edit.</param>
    public HlCursor( IList<HlInstruction> instructions ) : this(instructions, -1)
    {
    }

    /// <summary>
    ///     Initializes a cursor at the specified index. <c>-1</c> means before the
    ///     first instruction; <see cref="Count"/> means after the last instruction.
    /// </summary>
    /// <param name="instructions">The instruction list to edit.</param>
    /// <param name="index">The initial index.</param>
    public HlCursor( IList<HlInstruction> instructions, int index )
    {
        this.instructions = instructions;
        Index = index;
    }

    /// <summary>
    ///     Gets the underlying instruction list.
    /// </summary>
    public IList<HlInstruction> Instructions => instructions;

    /// <summary>
    ///     Gets the patcher this cursor belongs to, if it was created from one.
    /// </summary>
    public HlFunctionPatcher? Owner { get; internal set; }

    /// <summary>
    ///     Gets the number of instructions.
    /// </summary>
    public int Count => instructions.Count;

    /// <summary>
    ///     Gets or sets the cursor index. <c>-1</c> is before the first instruction,
    ///     <see cref="Count"/> is after the last one.
    /// </summary>
    public int Index {
        get => index;
        set {
            if (value < -1 || value > instructions.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            index = value;
        }
    }

    /// <summary>
    ///     Gets or sets the instruction the cursor points at, if any.
    /// </summary>
    public HlInstruction? Instr {
        get => index >= 0 && index < instructions.Count ? instructions[index] : null;
        set {
            var i = value is null ? -1 : instructions.IndexOf(value);
            Index = i < 0 ? -1 : i;
        }
    }

    /// <summary>
    ///     Gets the instruction after the cursor, if any.
    /// </summary>
    public HlInstruction? Next => index + 1 < instructions.Count ? instructions[index + 1] : null;

    /// <summary>
    ///     Gets the instruction before the cursor, if any.
    /// </summary>
    public HlInstruction? Previous => index - 1 >= 0 ? instructions[index - 1] : null;

    /// <summary>
    ///     Moves the cursor to the specified index.
    /// </summary>
    /// <param name="index">The target index.</param>
    /// <returns><see langword="true"/> when the index is valid.</returns>
    public bool Goto( int index )
    {
        if (index < -1 || index > Count)
        {
            return false;
        }
        Index = index;
        return true;
    }

    /// <summary>
    ///     Moves the cursor to the specified instruction.
    /// </summary>
    /// <param name="instruction">The target instruction.</param>
    /// <returns><see langword="true"/> when the instruction is in the list.</returns>
    public bool Goto( HlInstruction instruction )
    {
        var i = instructions.IndexOf(instruction);
        if (i < 0)
        {
            return false;
        }
        Index = i;
        return true;
    }

    /// <summary>
    ///     Moves the cursor forward to the next instruction matching all predicates.
    /// </summary>
    /// <param name="moveType">Whether to land before or after the match.</param>
    /// <param name="predicates">The predicates to match (all must be satisfied).</param>
    /// <returns><see langword="true"/> when a match was found.</returns>
    public bool GotoNext( MoveType moveType, params Func<HlInstruction, bool>[] predicates )
    {
        var start = Instr is null ? 0 : index + 1;
        for (var i = start; i < instructions.Count; i++)
        {
            if (Match(instructions[i], predicates))
            {
                MoveTo(i, moveType);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    ///     Moves the cursor forward to the next instruction matching all predicates,
    ///     landing before it.
    /// </summary>
    /// <param name="predicates">The predicates to match.</param>
    /// <returns><see langword="true"/> when a match was found.</returns>
    public bool GotoNext( params Func<HlInstruction, bool>[] predicates )
    {
        return GotoNext(MoveType.Before, predicates);
    }

    /// <summary>
    ///     Moves the cursor backward to the previous instruction matching all
    ///     predicates.
    /// </summary>
    /// <param name="moveType">Whether to land before or after the match.</param>
    /// <param name="predicates">The predicates to match.</param>
    /// <returns><see langword="true"/> when a match was found.</returns>
    public bool GotoPrev( MoveType moveType, params Func<HlInstruction, bool>[] predicates )
    {
        var start = Instr is null ? instructions.Count - 1 : index - 1;
        for (var i = start; i >= 0; i--)
        {
            if (Match(instructions[i], predicates))
            {
                MoveTo(i, moveType);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    ///     Moves the cursor backward to the previous instruction matching all
    ///     predicates, landing before it.
    /// </summary>
    /// <param name="predicates">The predicates to match.</param>
    /// <returns><see langword="true"/> when a match was found.</returns>
    public bool GotoPrev( params Func<HlInstruction, bool>[] predicates )
    {
        return GotoPrev(MoveType.Before, predicates);
    }

    /// <summary>
    ///     Emits a new instruction after the cursor and advances onto it.
    /// </summary>
    /// <param name="kind">The opcode kind.</param>
    /// <returns>The emitted instruction.</returns>
    public HlInstruction Emit( HlOpcodeKind kind )
    {
        return Emit(new HlInstruction(kind));
    }

    /// <summary>
    ///     Emits a new instruction after the cursor and advances onto it.
    /// </summary>
    /// <param name="kind">The opcode kind.</param>
    /// <param name="operands">The instruction operands.</param>
    /// <returns>The emitted instruction.</returns>
    public HlInstruction Emit( HlOpcodeKind kind, params HlOperand[] operands )
    {
        return Emit(new HlInstruction(kind, operands));
    }

    /// <summary>
    ///     Inserts an existing instruction after the cursor and advances onto it.
    /// </summary>
    /// <param name="instruction">The instruction to insert.</param>
    /// <returns>The inserted instruction.</returns>
    public HlInstruction Emit( HlInstruction instruction )
    {
        var at = Math.Min(index + 1, instructions.Count);
        instructions.Insert(at, instruction);
        index = at;
        return instruction;
    }

    /// <summary>
    ///     Removes the instruction at the cursor.
    /// </summary>
    /// <returns><see langword="true"/> when an instruction was removed.</returns>
    public bool Remove()
    {
        if (index < 0 || index >= instructions.Count)
        {
            return false;
        }

        instructions.RemoveAt(index);
        if (index > instructions.Count)
        {
            index = instructions.Count;
        }
        return true;
    }

    /// <summary>
    ///     Removes a range of instructions.
    /// </summary>
    /// <param name="start">The first index to remove.</param>
    /// <param name="count">The number of instructions to remove.</param>
    public void RemoveRange( int start, int count )
    {
        for (var i = 0; i < count; i++)
        {
            instructions.RemoveAt(start);
        }

        if (index > start)
        {
            index = Math.Max(start, index - count);
        }
        if (index > instructions.Count)
        {
            index = instructions.Count;
        }
    }

    /// <summary>
    ///     Creates a copy of this cursor at the same position.
    /// </summary>
    /// <returns>A new cursor over the same list.</returns>
    public HlCursor Clone()
    {
        return new(instructions, index);
    }

    private void MoveTo( int target, MoveType moveType )
    {
        index = moveType == MoveType.After ? target + 1 : target;
    }

    private static bool Match( HlInstruction instruction, Func<HlInstruction, bool>[] predicates )
    {
        foreach (var predicate in predicates)
        {
            if (!predicate(instruction))
            {
                return false;
            }
        }
        return true;
    }
}

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace HashlinkNET.Bytecode.Editing.LowLevel;

/// <summary>
///     A low-level editable view over an <see cref="HlFunction"/> operating on raw
///     integer operands. The function signature is read-only; local registers and
///     the raw opcode stream can be edited, and <see cref="Apply"/> writes the body
///     back (fixing branch offsets and discarding debug assigns).
/// </summary>
public sealed class HlRawFunctionPatcher
{
    private readonly HlTypeRef[] argumentRegisters;
    private readonly List<HlTypeRef> variables;
    private readonly List<HlRawInstruction> instructions;

    /// <summary>
    ///     Initializes a new patcher for the specified function.
    /// </summary>
    /// <param name="function">The function to edit.</param>
    public HlRawFunctionPatcher( HlFunction function )
    {
        Function = function;

        if (function.Type.Value is not HlTypeWithFun functionType)
        {
            throw new InvalidOperationException(
                $"Function {function.FunctionIndex} does not have a function type.");
        }

        FunctionType = functionType;
        ArgumentCount = functionType.FunctionDescription.Arguments.Length;

        if (function.LocalVariables.Length < ArgumentCount)
        {
            throw new InvalidDataException(
                $"Function {function.FunctionIndex} has {function.LocalVariables.Length} registers " +
                $"but its signature declares {ArgumentCount} arguments.");
        }

        argumentRegisters = function.LocalVariables[..ArgumentCount];
        variables = [.. function.LocalVariables[ArgumentCount..]];
        instructions = ParseOpcodes(function.Opcodes);
    }

    /// <summary>
    ///     Gets the bytecode file that owns the function.
    /// </summary>
    public HlCode Code => Function.Type.Code;

    /// <summary>
    ///     Gets the function being edited.
    /// </summary>
    public HlFunction Function { get; }

    /// <summary>
    ///     Gets the function type describing the (read-only) signature.
    /// </summary>
    public HlTypeWithFun FunctionType { get; }

    /// <summary>
    ///     Gets the number of arguments of the function.
    /// </summary>
    public int ArgumentCount { get; }

    /// <summary>
    ///     Gets the read-only argument types of the function signature.
    /// </summary>
    public IReadOnlyList<HlTypeRef> Arguments => FunctionType.FunctionDescription.Arguments;

    /// <summary>
    ///     Gets the read-only return type of the function signature.
    /// </summary>
    public HlTypeRef ReturnType => FunctionType.FunctionDescription.ReturnType;

    /// <summary>
    ///     Gets the editable local registers (variables) of the function, i.e. the
    ///     registers after the argument registers.
    /// </summary>
    public IList<HlTypeRef> Variables => variables;

    /// <summary>
    ///     Gets the editable raw instruction list of the function.
    /// </summary>
    public IList<HlRawInstruction> Instructions => instructions;

    /// <summary>
    ///     Creates a label that points at the given instruction, or at the end of
    ///     the body when <paramref name="target"/> is <see langword="null"/>.
    /// </summary>
    /// <param name="target">The instruction to point at.</param>
    /// <returns>A new label.</returns>
    public HlRawLabel CreateLabel( HlRawInstruction? target = null ) => new(target);

    /// <summary>
    ///     Adds an integer constant to the constant table (deduplicated) and returns
    ///     its index.
    /// </summary>
    /// <param name="value">The constant value.</param>
    /// <returns>The constant index.</returns>
    public int AddInt( int value )
    {
        var index = Code.Ints.IndexOf(value);
        if (index < 0)
        {
            index = Code.Ints.Count;
            Code.Ints.Add(value);
        }
        return index;
    }

    /// <summary>
    ///     Adds a floating-point constant to the constant table (deduplicated) and
    ///     returns its index.
    /// </summary>
    /// <param name="value">The constant value.</param>
    /// <returns>The constant index.</returns>
    public int AddFloat( double value )
    {
        var index = Code.Floats.IndexOf(value);
        if (index < 0)
        {
            index = Code.Floats.Count;
            Code.Floats.Add(value);
        }
        return index;
    }

    /// <summary>
    ///     Adds a string constant to the constant table (deduplicated) and returns
    ///     its index.
    /// </summary>
    /// <param name="value">The constant value.</param>
    /// <returns>The constant index.</returns>
    public int AddString( string value )
    {
        var index = Code.Strings.IndexOf(value);
        if (index < 0)
        {
            index = Code.Strings.Count;
            Code.Strings.Add(value);
            Code.StringLengths.Add(Encoding.UTF8.GetByteCount(value));
        }
        return index;
    }

    /// <summary>
    ///     Adds a type to the type table (deduplicated) and returns its index.
    /// </summary>
    /// <param name="type">The type to add.</param>
    /// <returns>The type index.</returns>
    public int AddType( HlType type )
    {
        var index = Code.Types.IndexOf(type);
        if (index < 0)
        {
            index = Code.Types.Count;
            type.TypeIndex = index;
            Code.Types.Add(type);
        }
        return index;
    }

    /// <summary>
    ///     Writes the edited body back into the function, recomputing branch
    ///     offsets and rebuilding the register list. Debug assignments are
    ///     discarded; debug line info is resized when the function has debug data.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     A branch label points to an instruction that is no longer part of the
    ///     body, or an instruction has an invalid number of operands.
    /// </exception>
    public void Apply()
    {
        var count = instructions.Count;
        var opcodes = new HlOpcode[count];
        Dictionary<HlRawInstruction, int>? indexMap = null;

        int IndexOf( HlRawInstruction target )
        {
            indexMap ??= BuildIndexMap(instructions);
            if (!indexMap.TryGetValue(target, out var index))
            {
                throw new InvalidOperationException(
                    "A branch label points to an instruction that is no longer part of the function body.");
            }
            return index;
        }

        for (var i = 0; i < count; i++)
        {
            var instruction = instructions[i];
            Validate(instruction);

            var data = new int[instruction.OperandCount + 1];
            data[0] = (int)instruction.Kind;

            for (var j = 0; j < instruction.OperandCount; j++)
            {
                var operand = instruction.Operands[j];
                data[j + 1] = operand.Label is { } label
                    ? (label.Target is null ? count : IndexOf(label.Target)) - (i + 1)
                    : operand.Value;
            }

            opcodes[i] = new HlOpcode(data);
        }

        Function.Opcodes = opcodes;

        var locals = new HlTypeRef[ArgumentCount + variables.Count];
        argumentRegisters.CopyTo(locals, 0);
        for (var i = 0; i < variables.Count; i++)
        {
            locals[ArgumentCount + i] = variables[i];
        }
        Function.LocalVariables = locals;

        // Assigns reference opcode positions, so they are meaningless after edits.
        Function.Assigns = [];

        if (Code.HasDebug)
        {
            var file = Function.Debug is { Length: > 0 } debug
                ? debug[0].FileName
                : Code.DebugFiles.FirstOrDefault();
            var line = Function.Debug is { Length: > 0 } debug2 ? debug2[0].Line : 0;

            var newDebug = new HlFunDebug[count];
            for (var i = 0; i < count; i++)
            {
                newDebug[i] = new(file, line);
            }
            Function.Debug = newDebug;
        }
    }

    private static Dictionary<HlRawInstruction, int> BuildIndexMap( List<HlRawInstruction> instructions )
    {
        var map = new Dictionary<HlRawInstruction, int>(instructions.Count);
        for (var i = 0; i < instructions.Count; i++)
        {
            map[instructions[i]] = i;
        }
        return map;
    }

    private static List<HlRawInstruction> ParseOpcodes( HlOpcode[] opcodes )
    {
        var result = new List<HlRawInstruction>(opcodes.Length);

        foreach (var opcode in opcodes)
        {
            var data = opcode.Data;
            var operands = new HlRawOperand[data.Length - 1];
            for (var i = 1; i < data.Length; i++)
            {
                operands[i - 1] = data[i];
            }
            result.Add(new HlRawInstruction(opcode.Kind, operands));
        }

        var labels = new Dictionary<int, HlRawLabel>();

        HlRawLabel LabelAt( int index )
        {
            if (index < 0 || index > result.Count)
            {
                throw new InvalidDataException($"Invalid branch target opcode index {index}.");
            }
            if (!labels.TryGetValue(index, out var label))
            {
                label = new HlRawLabel(index == result.Count ? null : result[index]);
                labels.Add(index, label);
            }
            return label;
        }

        for (var i = 0; i < result.Count; i++)
        {
            var instruction = result[i];
            var kind = instruction.Kind;

            if (kind is >= HlOpcodeKind.JTrue and <= HlOpcodeKind.JAlways ||
                kind == HlOpcodeKind.Trap)
            {
                var index = instruction.OperandCount - 1;
                instruction.Operands[index] = LabelAt(i + 1 + instruction.Operands[index].Value);
            }
            else if (kind == HlOpcodeKind.Switch)
            {
                var caseCount = instruction.Operands[1].Value;
                for (var j = 0; j < caseCount; j++)
                {
                    var index = 3 + j;
                    instruction.Operands[index] = LabelAt(i + 1 + instruction.Operands[index].Value);
                }
            }
        }

        return result;
    }

    [SuppressMessage("ReSharper", "SwitchStatementHandlesSomeKnownEnumValuesWithDefault")]
    private static void Validate( HlRawInstruction instruction )
    {
        var expected = instruction.Kind.GetArgumentCount();
        if (expected >= 0)
        {
            if (instruction.OperandCount != expected)
            {
                throw new InvalidOperationException(
                    $"Opcode '{instruction.Kind}' expects {expected} operands but got {instruction.OperandCount}.");
            }
            return;
        }

        // Variable-length opcodes.
        switch (instruction.Kind)
        {
            case HlOpcodeKind.Switch:
                if (instruction.OperandCount < 3)
                {
                    throw new InvalidOperationException(
                        $"Opcode 'Switch' expects at least 3 operands but got {instruction.OperandCount}.");
                }
                if (instruction.OperandCount != 3 + instruction.Operands[1].Value)
                {
                    throw new InvalidOperationException(
                        $"Opcode 'Switch' has {instruction.OperandCount - 3} target operands but declares " +
                        $"{instruction.Operands[1].Value} cases.");
                }
                break;

            case HlOpcodeKind.CallN:
            case HlOpcodeKind.CallClosure:
            case HlOpcodeKind.CallMethod:
            case HlOpcodeKind.CallThis:
            case HlOpcodeKind.MakeEnum:
                if (instruction.OperandCount < 3)
                {
                    throw new InvalidOperationException(
                        $"Opcode '{instruction.Kind}' expects at least 3 operands but got {instruction.OperandCount}.");
                }
                if (instruction.OperandCount != 3 + instruction.Operands[2].Value)
                {
                    throw new InvalidOperationException(
                        $"Opcode '{instruction.Kind}' has {instruction.OperandCount - 3} argument operands but declares " +
                        $"{instruction.Operands[2].Value} arguments.");
                }
                break;

            default:
                throw new InvalidOperationException(
                    $"Opcode '{instruction.Kind}' has an unsupported variable operand count.");
        }
    }
}

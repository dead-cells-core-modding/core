using HashlinkNET.Bytecode.Editing.LowLevel;
using HashlinkNET.Bytecode.OpCodeParser;

namespace HashlinkNET.Bytecode.Editing;

/// <summary>
///     A high-level editable view over an <see cref="HlFunction"/>, analogous to a
///     Mono.Cecil <c>MethodBody</c>. It exposes a list of <see cref="HlInstruction"/>
///     values whose operands are resolved semantic values. The function signature is
///     read-only; <see cref="Apply"/> converts the instructions back to raw opcodes
///     through the low-level <see cref="HlRawFunctionPatcher"/>.
/// </summary>
public sealed class HlFunctionPatcher
{
    private const int PayloadBaseMask = 0xFFFF;
    private const int PayloadVariableCount = 1;
    private const int PayloadRegister = 2;
    private const int PayloadType = 4;
    private const int PayloadFunction = 8;
    private const int PayloadOffset = 16;
    private const int PayloadImpl = 32;
    private const int PayloadInt = 64;
    private const int PayloadFloat = 128;
    private const int PayloadString = 256;
    private const int PayloadBytes = 512;
    private const int PayloadGlobal = 1024;
    private const int PayloadEnumField = 2048;
    private const int PayloadField = 4096;
    private const int PayloadProto = 8192;

    private readonly HlRawFunctionPatcher raw;
    private readonly List<HlInstruction> instructions;

    /// <summary>
    ///     Initializes a new high-level patcher for the specified function.
    /// </summary>
    /// <param name="function">The function to edit.</param>
    public HlFunctionPatcher( HlFunction function ) : this(new HlRawFunctionPatcher(function))
    {
    }

    /// <summary>
    ///     Initializes a new high-level patcher on top of an existing low-level
    ///     patcher.
    /// </summary>
    /// <param name="raw">The low-level patcher to wrap.</param>
    public HlFunctionPatcher( HlRawFunctionPatcher raw )
    {
        this.raw = raw;
        instructions = ReadInstructions(raw.Instructions);
    }

    /// <summary>
    ///     Gets the wrapped low-level patcher.
    /// </summary>
    public HlRawFunctionPatcher Raw => raw;

    /// <summary>
    ///     Gets the bytecode file that owns the function.
    /// </summary>
    public HlCode Code => raw.Code;

    /// <summary>
    ///     Gets the function being edited.
    /// </summary>
    public HlFunction Function => raw.Function;

    /// <summary>
    ///     Gets the function type describing the (read-only) signature.
    /// </summary>
    public HlTypeWithFun FunctionType => raw.FunctionType;

    /// <summary>
    ///     Gets the number of arguments of the function.
    /// </summary>
    public int ArgumentCount => raw.ArgumentCount;

    /// <summary>
    ///     Gets the read-only argument types of the function signature.
    /// </summary>
    public IReadOnlyList<HlTypeRef> Arguments => raw.Arguments;

    /// <summary>
    ///     Gets the read-only return type of the function signature.
    /// </summary>
    public HlTypeRef ReturnType => raw.ReturnType;

    /// <summary>
    ///     Gets the editable local registers (variables) of the function.
    /// </summary>
    public IList<HlTypeRef> Variables => raw.Variables;

    /// <summary>
    ///     Gets the editable instruction list of the function.
    /// </summary>
    public List<HlInstruction> Instructions => instructions;

    /// <summary>
    ///     Creates a cursor over the instruction list.
    /// </summary>
    /// <param name="index">The initial cursor index (-1 means before the first instruction).</param>
    /// <returns>A new cursor.</returns>
    public HlCursor CreateCursor( int index = -1 ) => new(instructions, index)
    {
        Owner = this
    };

    /// <summary>
    ///     Adds an integer constant to the constant table (deduplicated) and returns
    ///     its index.
    /// </summary>
    /// <param name="value">The constant value.</param>
    /// <returns>The constant index.</returns>
    public int AddInt( int value ) => raw.AddInt(value);

    /// <summary>
    ///     Adds a floating-point constant to the constant table (deduplicated) and
    ///     returns its index.
    /// </summary>
    /// <param name="value">The constant value.</param>
    /// <returns>The constant index.</returns>
    public int AddFloat( double value ) => raw.AddFloat(value);

    /// <summary>
    ///     Adds a string constant to the constant table (deduplicated) and returns
    ///     its index.
    /// </summary>
    /// <param name="value">The constant value.</param>
    /// <returns>The constant index.</returns>
    public int AddString( string value ) => raw.AddString(value);

    /// <summary>
    ///     Writes the edited instructions back into the function through the
    ///     low-level patcher, recomputing constant indices and branch offsets.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     A branch target no longer belongs to the body, or a resolved operand cannot
    ///     be converted back to an index.
    /// </exception>
    public void Apply()
    {
        var rawInstructions = raw.Instructions;
        rawInstructions.Clear();

        var map = new Dictionary<HlInstruction, HlRawInstruction>(instructions.Count);
        foreach (var instruction in instructions)
        {
            var rawInstruction = new HlRawInstruction(instruction.Kind);
            rawInstructions.Add(rawInstruction);
            map[instruction] = rawInstruction;
        }

        for (var i = 0; i < instructions.Count; i++)
        {
            var instruction = instructions[i];
            var rawInstruction = (HlRawInstruction)rawInstructions[i];
            WriteRawOperands(instruction, rawInstruction, map);
        }

        raw.Apply();

        for (var i = 0; i < instructions.Count; i++)
        {
            instructions[i].Offset = i;
        }
    }

    private List<HlInstruction> ReadInstructions( IList<HlRawInstruction> rawInstructions )
    {
        var result = new List<HlInstruction>(rawInstructions.Count);
        var map = new Dictionary<HlRawInstruction, HlInstruction>(rawInstructions.Count);

        foreach (var rawInstruction in rawInstructions)
        {
            var instruction = new HlInstruction(rawInstruction.Kind);
            result.Add(instruction);
            map[rawInstruction] = instruction;
        }

        for (var i = 0; i < rawInstructions.Count; i++)
        {
            var rawInstruction = rawInstructions[i];
            var instruction = result[i];
            ReadRawOperands(rawInstruction, instruction, map);
            instruction.Offset = i;
        }

        return result;
    }

    /// <summary>
    ///     Reads the raw operands of an instruction into its high-level operands,
    ///     hiding the implicit count operand of variable-arity opcodes.
    /// </summary>
    private void ReadRawOperands(
        HlRawInstruction rawInstruction,
        HlInstruction instruction,
        Dictionary<HlRawInstruction, HlInstruction> map )
    {
        var variable = TryGetVariableInfo(rawInstruction.Kind, out _, out var countIndex);
        var rawPayloads = GetRawPayloads(rawInstruction.Kind, rawInstruction.OperandCount);

        for (var r = 0; r < rawInstruction.OperandCount; r++)
        {
            if (variable && r == countIndex)
            {
                continue;
            }

            instruction.Operands.Add(FromRawOperand(rawInstruction, rawInstruction.Operands[r], rawPayloads, r, map));
        }
    }

    /// <summary>
    ///     Writes the high-level operands of an instruction into a raw instruction,
    ///     reinserting the implicit count operand of variable-arity opcodes.
    /// </summary>
    private void WriteRawOperands(
        HlInstruction instruction,
        HlRawInstruction rawInstruction,
        Dictionary<HlInstruction, HlRawInstruction> map )
    {
        var variable = TryGetVariableInfo(instruction.Kind, out var payloadCount, out var countIndex);
        var highCount = instruction.Operands.Count;

        if (!variable)
        {
            var fixedPayloads = GetRawPayloads(instruction.Kind, highCount);
            rawInstruction.Operands.Clear();
            for (var j = 0; j < highCount; j++)
            {
                rawInstruction.Operands.Add(ToRawOperand(instruction, instruction.Operands[j], fixedPayloads, j, map));
            }
            return;
        }

        var variableCount = highCount - (payloadCount - 1);
        if (variableCount < 0)
        {
            throw new InvalidOperationException(
                $"Opcode '{instruction.Kind}' expects at least {payloadCount - 1} operands but got {highCount}.");
        }

        var totalRaw = payloadCount + variableCount;
        var rawPayloads = GetRawPayloads(instruction.Kind, totalRaw);

        var highPayloads = new HlOpCode.PayloadKind[highCount];
        for (var h = 0; h < highCount; h++)
        {
            highPayloads[h] = rawPayloads[h < countIndex ? h : h + 1];
        }

        // CallMethod counts the implicit type-provider register as an extra
        // argument, so its count is one larger than the variable operand count.
        var countValue = variableCount + (instruction.Kind == HlOpcodeKind.CallMethod ? 1 : 0);

        rawInstruction.Operands.Clear();
        var high = 0;
        for (var r = 0; r < totalRaw; r++)
        {
            if (r == countIndex)
            {
                rawInstruction.Operands.Add(countValue);
                continue;
            }

            rawInstruction.Operands.Add(ToRawOperand(instruction, instruction.Operands[high], highPayloads, high, map));
            high++;
        }
    }

    private static bool TryGetVariableInfo( HlOpcodeKind kind, out int payloadCount, out int countIndex )
    {
        var meta = HlOpCodes.OpCodes[(int)kind];
        payloadCount = meta.Payloads.Length;
        countIndex = -1;

        if (meta.VariablePayload is null)
        {
            return false;
        }

        for (var i = 0; i < meta.Payloads.Length; i++)
        {
            if (((int)meta.Payloads[i] & PayloadBaseMask) == PayloadVariableCount)
            {
                countIndex = i;
                return true;
            }
        }

        return false;
    }

    private static HlOpCode.PayloadKind[] GetRawPayloads( HlOpcodeKind kind, int count )
    {
        var meta = HlOpCodes.OpCodes[(int)kind];
        var payloads = new HlOpCode.PayloadKind[count];
        for (var j = 0; j < count; j++)
        {
            payloads[j] = j < meta.Payloads.Length
                ? meta.Payloads[j]
                : meta.VariablePayload ?? HlOpCode.PayloadKind.Impl;
        }
        return payloads;
    }

    private static HlOperandKind KindOf( HlOpCode.PayloadKind payload )
    {
        return ((int)payload & PayloadBaseMask) switch
        {
            PayloadRegister => HlOperandKind.Register,
            PayloadType => HlOperandKind.Type,
            PayloadFunction => HlOperandKind.Function,
            PayloadOffset => HlOperandKind.Offset,
            PayloadImpl => HlOperandKind.Immediate,
            PayloadInt => HlOperandKind.IntConstant,
            PayloadFloat => HlOperandKind.FloatConstant,
            PayloadString => HlOperandKind.StringConstant,
            PayloadBytes => HlOperandKind.BytesConstant,
            PayloadGlobal => HlOperandKind.Global,
            PayloadEnumField => HlOperandKind.EnumField,
            PayloadField => HlOperandKind.Field,
            PayloadProto => HlOperandKind.Proto,
            PayloadVariableCount => HlOperandKind.VariableCount,
            _ => HlOperandKind.None,
        };
    }

    private HlOperand FromRawOperand(
        HlRawInstruction instruction,
        HlRawOperand operand,
        HlOpCode.PayloadKind[] payloads,
        int index,
        Dictionary<HlRawInstruction, HlInstruction> map )
    {
        if (operand.Label is { } label)
        {
            var target = label.Target is not null && map.TryGetValue(label.Target, out var mapped) ? mapped : null;
            return HlOperand.TargetOperand(target);
        }

        var raw = operand.Value;
        var kind = KindOf(payloads[index]);

        return kind switch
        {
            HlOperandKind.Register => HlOperand.Register(raw),
            HlOperandKind.Type => SafeGetType(raw) is { } type
                ? HlOperand.Type(type)
                : new HlOperand(kind, null, raw),
            HlOperandKind.Function => SafeGetFunction(raw) is { } function
                ? HlOperand.Function(function)
                : new HlOperand(kind, null, raw),
            HlOperandKind.Field => ResolveField(instruction, payloads, index, raw) is { } field
                ? HlOperand.Field(field)
                : new HlOperand(kind, null, raw),
            HlOperandKind.Global => HlOperand.Global(raw),
            HlOperandKind.IntConstant => SafeGetInt(raw) is { } value
                ? HlOperand.IntConstant(value)
                : new HlOperand(kind, null, raw),
            HlOperandKind.FloatConstant => SafeGetFloat(raw) is { } value
                ? HlOperand.FloatConstant(value)
                : new HlOperand(kind, null, raw),
            HlOperandKind.StringConstant => SafeGetString(raw) is { } value
                ? HlOperand.StringConstant(value)
                : new HlOperand(kind, null, raw),
            HlOperandKind.Offset => new HlOperand(kind, null, raw),
            HlOperandKind.BytesConstant => HlOperand.BytesConstant(raw),
            HlOperandKind.EnumField => HlOperand.EnumField(raw),
            HlOperandKind.Proto => ResolveProto(instruction, payloads, index, raw) is { } proto
                ? HlOperand.Proto(proto)
                : new HlOperand(kind, null, raw),
            HlOperandKind.VariableCount => HlOperand.VariableCount(raw),
            HlOperandKind.Immediate => HlOperand.Immediate(raw),
            _ => new HlOperand(kind, raw, raw),
        };
    }

    private HlRawOperand ToRawOperand(
        HlInstruction instruction,
        HlOperand operand,
        HlOpCode.PayloadKind[] payloads,
        int index,
        Dictionary<HlInstruction, HlRawInstruction> map )
    {
        switch (operand.Kind)
        {
            case HlOperandKind.Type:
                if (operand.Value is HlType type)
                {
                    var typeIndex = type.TypeIndex;
                    if ((uint)typeIndex >= (uint)Code.Types.Count || !ReferenceEquals(Code.Types[typeIndex], type))
                    {
                        throw new InvalidOperationException(
                            $"Type '{type.GetShortName()}' does not belong to the function's bytecode file.");
                    }
                    return typeIndex;
                }
                return operand.RawIndex;

            case HlOperandKind.Function:
                return operand.Value is HlFunction function ? function.FunctionIndex : operand.RawIndex;

            case HlOperandKind.Field:
                return operand.Value is HlObjField field
                    ? GetFieldIndex(instruction, payloads, index, field)
                    : operand.RawIndex;

            case HlOperandKind.Global:
                return operand.Value is int globalIndex ? globalIndex : operand.RawIndex;

            case HlOperandKind.Proto:
                return operand.Value is HlObjProto proto ? proto.PIndex : operand.RawIndex;

            case HlOperandKind.IntConstant:
                return operand.Value is int intValue ? raw.AddInt(intValue) : operand.RawIndex;

            case HlOperandKind.FloatConstant:
                return operand.Value is double floatValue ? raw.AddFloat(floatValue) : operand.RawIndex;

            case HlOperandKind.StringConstant:
                return operand.Value is string stringValue ? raw.AddString(stringValue) : operand.RawIndex;

            case HlOperandKind.Offset:
                var target = operand.Value as HlInstruction;
                HlRawInstruction? rawTarget = null;
                if (target is not null && !map.TryGetValue(target, out rawTarget))
                {
                    throw new InvalidOperationException(
                        "A branch target instruction is no longer part of the function body.");
                }
                return new HlRawLabel(rawTarget);

            case HlOperandKind.Register:
            case HlOperandKind.Immediate:
            case HlOperandKind.EnumField:
            case HlOperandKind.VariableCount:
            case HlOperandKind.BytesConstant:
            case HlOperandKind.None:
                return operand.Value is int value ? value : operand.RawIndex;

            default:
                throw new InvalidOperationException($"Operand kind '{operand.Kind}' cannot be written back.");
        }
    }

    internal HlType? GetRegisterType( int index )
    {
        var locals = raw.Function.LocalVariables;
        return (uint)index < (uint)locals.Length ? locals[index].Value : null;
    }

    private HlType? SafeGetType( int index )
    {
        return (uint)index < (uint)Code.Types.Count ? Code.GetHlType(index) : null;
    }

    private HlFunction? SafeGetFunction( int index )
    {
        return (uint)index < (uint)Code.FunctionIndexes.Length ? Code.GetFunctionById(index) : null;
    }

    private int? SafeGetInt( int index )
    {
        return (uint)index < (uint)Code.Ints.Count ? Code.Ints[index] : null;
    }

    private double? SafeGetFloat( int index )
    {
        return (uint)index < (uint)Code.Floats.Count ? Code.Floats[index] : null;
    }

    private string? SafeGetString( int index )
    {
        return (uint)index < (uint)Code.Strings.Count ? Code.GetUString(index) : null;
    }

    private HlObjField? ResolveField( HlRawInstruction instruction, HlOpCode.PayloadKind[] payloads, int index, int fieldIndex )
    {
        var type = GetProviderTypeFromRaw(instruction, payloads, index);
        return type is null ? null : FindField(type, fieldIndex);
    }

    private HlObjProto? ResolveProto( HlRawInstruction instruction, HlOpCode.PayloadKind[] payloads, int index, int protoIndex )
    {
        var type = GetProviderTypeFromRaw(instruction, payloads, index);
        return type is null ? null : FindProto(type, protoIndex);
    }

    private int GetFieldIndex( HlInstruction instruction, HlOpCode.PayloadKind[] payloads, int index, HlObjField field )
    {
        var type = GetProviderTypeFromInstruction(instruction, payloads, index);
        if (type is null)
        {
            throw new InvalidOperationException(
                "Unable to determine the object type required to resolve the field.");
        }
        var fieldIndex = FindFieldIndex(type, field);
        if (fieldIndex < 0)
        {
            throw new InvalidOperationException(
                $"Field '{field.Name}' does not belong to the operand's object type.");
        }
        return fieldIndex;
    }

    private HlType? GetProviderTypeFromRaw( HlRawInstruction instruction, HlOpCode.PayloadKind[] payloads, int index )
    {
        if (((int)payloads[index] & (int)HlOpCode.PayloadKind.DeclaringOnThis) != 0)
        {
            return GetRegisterType(0);
        }

        for (var j = 0; j < instruction.OperandCount && j < payloads.Length; j++)
        {
            if (((int)payloads[j] & (int)HlOpCode.PayloadKind.TypeProvider) != 0)
            {
                return GetRegisterType(instruction.Operands[j].Value);
            }
        }
        return null;
    }

    private HlType? GetProviderTypeFromInstruction( HlInstruction instruction, HlOpCode.PayloadKind[] payloads, int index )
    {
        if (((int)payloads[index] & (int)HlOpCode.PayloadKind.DeclaringOnThis) != 0)
        {
            return GetRegisterType(0);
        }

        for (var j = 0; j < instruction.Operands.Count && j < payloads.Length; j++)
        {
            if (((int)payloads[j] & (int)HlOpCode.PayloadKind.TypeProvider) != 0)
            {
                var operand = instruction.Operands[j];
                var register = operand.Value is int value ? value : operand.RawIndex;
                return GetRegisterType(register);
            }
        }
        return null;
    }

    private static HlObjProto? FindProto( HlType type, int protoIndex )
    {
        return type is HlTypeWithObj obj ? obj.Obj.FindProto(protoIndex) : null;
    }

    private static HlObjField? FindField( HlType type, int fieldIndex )
    {
        if (fieldIndex < 0)
        {
            return null;
        }

        if (type is HlTypeWithVirtual @virtual)
        {
            return fieldIndex < @virtual.Virtual.Fields.Length
                ? @virtual.Virtual.Fields[fieldIndex]
                : null;
        }

        return type is HlTypeWithObj obj ? obj.Obj.FindField(fieldIndex) : null;
    }

    private static int FindFieldIndex( HlType type, HlObjField field )
    {
        if (type is HlTypeWithVirtual @virtual)
        {
            for (var i = 0; i < @virtual.Virtual.Fields.Length; i++)
            {
                if (ReferenceEquals(@virtual.Virtual.Fields[i], field))
                {
                    return i;
                }
            }
            return -1;
        }

        return type is HlTypeWithObj obj ? obj.Obj.FindFieldIndex(field) : -1;
    }
}

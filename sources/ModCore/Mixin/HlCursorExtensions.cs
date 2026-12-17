using Hashlink;
using Hashlink.Marshaling;
using HashlinkNET.Bytecode;
using HashlinkNET.Bytecode.Editing;

namespace ModCore.Mixin
{
    /// <summary>
    ///     Editing helpers for <see cref="HlCursor"/>.
    /// </summary>
    public static class HlCursorExtensions
    {
        /// <summary>
        ///     Inserts a call to a managed delegate at the cursor position.
        ///     <para>
        ///     The call is emitted as a dynamic closure invocation: a <c>dyn</c> global
        ///     is added to hold the closure, a <c>dyn</c> register loads it, and
        ///     <c>CallClosure</c> invokes it with the (dynamically converted) arguments.
        ///     Non-dynamic return values are unboxed from the result with <c>SafeCast</c>.
        ///     The closure is written into the global when advanced modules initialize.
        ///     </para>
        /// </summary>
        /// <param name="cursor">The cursor at which to insert the call.</param>
        /// <param name="callback">The delegate to invoke.</param>
        /// <param name="arguments">The call arguments; each must be a register operand.</param>
        /// <param name="output">
        ///     The destination register for the return value, or <see langword="null"/>
        ///     to ignore it.
        /// </param>
        /// <exception cref="InvalidOperationException">
        ///     The cursor is not attached to an <see cref="HlFunctionPatcher"/>.
        /// </exception>
        /// <exception cref="ArgumentException">
        ///     An argument or the output is not a register operand.
        /// </exception>
        public static void EmitCall(
            this HlCursor cursor,
            Delegate callback,
            ReadOnlySpan<HlOperand> arguments,
            HlOperand? output = null )
        {
            ArgumentNullException.ThrowIfNull(callback);

            HlDeferredCalls.EnsureNotFlushed();

            var patcher = cursor.Owner ?? throw new InvalidOperationException(
                "The cursor must be created through HlFunctionPatcher.CreateCursor to emit a call.");
            var code = patcher.Code;
            var dynType = GetOrAddDynType(code);

            var outputRegister = -1;
            if (output is { } outputOperand)
            {
                if (outputOperand.Kind != HlOperandKind.Register || outputOperand.Value is not int register)
                {
                    throw new ArgumentException("The output operand must be a register.", nameof(output));
                }
                outputRegister = register;
            }

            // CallClosure's dyn path requires dynamic-compatible argument registers.
            // Object-like values (objects, closures, arrays, enums, ...) are already
            // dynamic-compatible in HashLink: their pointer is the vdynamic value and
            // must be passed as-is. Boxing them with ToDyn would hand the callee a
            // vdynamic whose type is the object type, and hl_dyn_castp does not unbox
            // such values (hl_is_dynamic is true for object types), so the callee would
            // receive the box instead of the object.
            var dynArguments = new HlOperand[arguments.Length];
            for (var i = 0; i < arguments.Length; i++)
            {
                var argument = arguments[i];
                if (argument.Kind != HlOperandKind.Register || argument.Value is not int register)
                {
                    throw new ArgumentException("Call arguments must be register operands.", nameof(arguments));
                }

                if (IsDynamicCompatible(GetRegisterType(patcher, register).Kind))
                {
                    dynArguments[i] = argument;
                }
                else
                {
                    var temp = AddDynVariable(patcher, dynType);
                    cursor.Emit(HlOpcodeKind.ToDyn, HlOperand.Register(temp), HlOperand.Register(register));
                    dynArguments[i] = HlOperand.Register(temp);
                }
            }

            // Add a dyn global that will hold the delegate's closure.
            var globalIndex = code.Globals.Count;
            code.Globals.Add(dynType);
            HlDeferredCalls.Register(code, globalIndex, callback);

            var closureRegister = AddDynVariable(patcher, dynType);

            var outputType = outputRegister >= 0 ? GetRegisterType(patcher, outputRegister) : null;

            int callDestination;
            bool convert;
            if (outputType is null || outputType.Kind == HlTypeKind.Dyn)
            {
                callDestination = outputRegister >= 0 ? outputRegister : AddDynVariable(patcher, dynType);
                convert = false;
            }
            else
            {
                callDestination = AddDynVariable(patcher, dynType);
                convert = true;
            }

            cursor.Emit(
                HlOpcodeKind.GetGlobal,
                HlOperand.Register(closureRegister),
                HlOperand.Global(globalIndex));

            var callOperands = new List<HlOperand>(2 + dynArguments.Length)
            {
                HlOperand.Register(callDestination),
                HlOperand.Register(closureRegister),
            };
            callOperands.AddRange(dynArguments);
            cursor.Emit(HlOpcodeKind.CallClosure, [.. callOperands]);

            if (convert)
            {
                cursor.Emit(
                    HlOpcodeKind.SafeCast,
                    HlOperand.Register(outputRegister),
                    HlOperand.Register(callDestination));
            }
        }

        private static bool IsDynamicCompatible( HlTypeKind kind )
        {
            var typeKind = (TypeKind)kind;
            // hl_is_dynamic is false for HMETHOD, while IsManagedPointer includes it.
            return typeKind != TypeKind.HMETHOD && typeKind.IsManagedPointer();
        }

        private static HlTypeRef GetOrAddDynType( HlCode code )
        {
            for (var i = 0; i < code.Types.Count; i++)
            {
                if (code.Types[i].Kind == HlTypeKind.Dyn)
                {
                    return code.GetHlTypeRef(i);
                }
            }

            var type = new HlType(HlTypeKind.Dyn)
            {
                TypeIndex = code.Types.Count,
            };
            code.Types.Add(type);
            return code.GetHlTypeRef(type.TypeIndex);
        }

        private static int AddDynVariable( HlFunctionPatcher patcher, HlTypeRef dynType )
        {
            var index = patcher.ArgumentCount + patcher.Variables.Count;
            patcher.Variables.Add(dynType);
            return index;
        }

        private static HlType GetRegisterType( HlFunctionPatcher patcher, int register )
        {
            var argumentCount = patcher.ArgumentCount;
            if ((uint)register < (uint)argumentCount)
            {
                return patcher.Function.LocalVariables[register].Value;
            }

            var localIndex = register - argumentCount;
            if ((uint)localIndex < (uint)patcher.Variables.Count)
            {
                return patcher.Variables[localIndex].Value;
            }

            if ((uint)register < (uint)patcher.Function.LocalVariables.Length)
            {
                return patcher.Function.LocalVariables[register].Value;
            }

            throw new ArgumentOutOfRangeException(
                nameof(register), register, "The register does not exist on the function.");
        }
    }
}

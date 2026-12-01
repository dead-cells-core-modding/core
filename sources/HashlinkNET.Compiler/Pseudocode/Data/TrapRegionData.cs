using Mono.Cecil;
using Mono.Cecil.Cil;

namespace HashlinkNET.Compiler.Pseudocode.Data
{
    /// <summary>
    /// Describes a try-catch region discovered during basic block analysis.
    /// Boundaries are first recorded as HL opcode positions (stable across
    /// BB transformations), then resolved to IL <see cref="Instruction"/>
    /// references after IL emission.
    /// </summary>
    internal class TrapRegionData
    {
        /// <summary>Register index where the caught exception value is stored.</summary>
        public required int ExceptionRegIndex {
            get; init;
        }

        /// <summary>
        /// <see langword="true"/> when the handler code is also the normal
        /// continuation (Haxe "fall-through" layout): the try body's normal
        /// completion falls directly into the handler. In that case the handler
        /// instructions must be treated as ordinary code and the catch is
        /// synthesized, because CLR forbids falling into a catch handler.
        /// </summary>
        public bool HandlerIsContinuation {
            get; init;
        }

        /// <summary>HL opcode position of the <c>Trap</c> instruction.</summary>
        public required int TrapOpcodePosition {
            get; init;
        }

        /// <summary>
        /// HL opcode position of the first instruction of the try body.
        /// This skips the <c>Trap</c> opcode and any modern <c>Catch</c>
        /// metadata opcodes that immediately follow it.
        /// </summary>
        public required int TryStartPosition {
            get; init;
        }

        /// <summary>
        /// HL opcode position of the catch handler entry point
        /// (equal to <c>TrapOpcodePosition + 1 + offset</c>).
        /// </summary>
        public required int CatchHandlerPosition {
            get; init;
        }

        /// <summary>
        /// HL opcode position of the <c>EndTrap</c> that closes the try body.
        /// In Hashlink this is the single <c>EndTrap(true)</c> for the trap; there
        /// is no second <c>EndTrap</c> that closes the handler.
        /// </summary>
        public required int TryEndPosition {
            get; set;
        }

        /// <summary>
        /// HL opcode position just past the catch handler. Derived from the
        /// jump-over emitted after the try body, or from the handler's
        /// reachable extent for layouts without a jump-over.
        /// </summary>
        public required int HandlerEndPosition {
            get; set;
        }

        // Resolved after IL emission (by SetupExceptionHandlersStep):
        public Instruction? TryStart {
            get; set;
        }
        public Instruction? TryEnd {
            get; set;
        }
        public Instruction? HandlerStart {
            get; set;
        }
        public Instruction? HandlerEnd {
            get; set;
        }

        /// <summary>Resolved .NET type for the catch filter, or <c>null</c> for catch-all.</summary>
        public TypeReference? CatchType {
            get; set;
        }
    }
}

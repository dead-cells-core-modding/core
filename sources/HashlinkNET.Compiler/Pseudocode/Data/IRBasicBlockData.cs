
using HashlinkNET.Compiler.Pseudocode.IR;
using Mono.Cecil.Cil;

namespace HashlinkNET.Compiler.Pseudocode.Data
{
    class IRBasicBlockData
    {
        public readonly Instruction endInst = Instruction.Create(OpCodes.Nop);
        public readonly Instruction startInst = Instruction.Create(OpCodes.Nop);
        public readonly List<IRBasicBlockData> parents = [];
        public readonly List<Transition> transitions = [];
        public IRBasicBlockData? defaultTransition;
        public readonly List<IRResult> ir = [];
        public int startInHlbc;
        public int endInHlbc;
        public int index;

        /// <summary>
        /// Registers whose value is live on exit of this block (i.e. a successor
        /// may read them before assigning). Filled by the dataflow pass and used
        /// by later IL-level optimizations.
        /// </summary>
        public HashSet<HlFuncRegisterData>? liveOutRegs;

        public void AddIR( IRBase ir )
        {
            this.ir.Add(ir);
        }

        public record class Transition
        (
            IRBasicBlockData Target,
            TransitionKind Kind
        );
    }
}

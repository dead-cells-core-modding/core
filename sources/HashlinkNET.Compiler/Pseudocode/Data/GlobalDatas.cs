
using HashlinkNET.Bytecode;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace HashlinkNET.Compiler.Pseudocode.Data
{
    record class FuncEmitGlobalData(
        HlFunction Function,
        HlTypeFun FuncType,
        MethodDefinition Definition
        )
    {

        public List<HlBasicBlockData> HlBasicBlocks {
            get;
        } = [];
        public List<IRBasicBlockData> IRBasicBlocks {
            get;
        } = [];
        public Dictionary<int, List<string>> Assigns {
            get;
        } = [];
        public int VariablesCount {
            get; set;
        }

        public List<HlFuncRegisterData> LocalRegisters {
            get; set;
        } = [];
        public List<HlFuncRegisterData?> Registers {
            get;
        } = [];
        public List<TrapRegionData> TrapRegions {
            get;
        } = [];

        // Synthetic catch handlers built for fall-through traps whose handler
        // code doubles as the normal continuation. Each entry maps the emitted
        // handler to its terminal `leave`; HandlerEnd is resolved to leave.Next
        // after all instruction appends are finished.
        public List<(ExceptionHandler Handler, Instruction Leave)> SyntheticExceptionHandlers {
            get;
        } = [];
    }
}

using HashlinkNET.Bytecode;
using HashlinkNET.Compiler.Data;
using HashlinkNET.Compiler.Pseudocode.Data;
using HashlinkNET.Compiler.Pseudocode.Steps;
using HashlinkNET.Compiler.Pseudocode.Steps.Backend;

namespace HashlinkNET.Compiler.Pseudocode
{
    internal class FunctionCompiler(
        HlFunction function,
        FuncData func,
        IDataContainer parent) : BaseCompiler
    {
        protected override void InstallSteps()
        {
            AddStep<GenerateFuncRegsStep>();
            AddStep<SplitBasicBlocksStep>();

            AddStep<ParseOpCodesStep>();
            AddStep<MergeNewCtorStep>();
            AddStep<PeepholeIRStep>();

            //Backend
            AddStep<LinearizeBasicBlocksStep>();
            AddStep<EmitILStep>();
            AddStep<PinPointerLocalsStep>();
            AddStep<SetupExceptionHandlersStep>();
            AddStep<NormalizeExceptionRegionsStep>();
            AddStep<FixHandlerBranchesStep>();
            AddStep<StackStoreEliminationStep>();
            AddStep<VerifyStackNeutralityStep>();
            AddStep<RemoveNopILStep>();
            AddStep<OptimizeILStep>();
            AddStep<FixExceptionRegionNestingStep>();
            AddStep<ForceMaxStackStep>();
        }

        protected override void BeforeRun()
        {
            data.Parent = parent;
            data.AddGlobalData<FuncEmitGlobalData>(new(
                function,
                ((HlTypeWithFun)function.Type.Value).FunctionDescription,
                func.Definition
                ));
        }
    }
}

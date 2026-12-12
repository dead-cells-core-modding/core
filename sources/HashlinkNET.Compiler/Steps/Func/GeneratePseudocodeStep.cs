using HashlinkNET.Bytecode;
using HashlinkNET.Compiler.Data;
using HashlinkNET.Compiler.Pseudocode;
using Mono.Cecil;
using MonoMod.Utils;

namespace HashlinkNET.Compiler.Steps.Func
{
    internal class GeneratePseudocodeStep : ParallelCompileStep<HlFunction>
    {
        private const int GcInterval = 7000;
        private int processedCount = 0;
        protected override void Execute( IDataContainer container, HlFunction item, int index )
        {
            var fd = container.GetData<FuncData>(item);

            // Snapshot the source function's hash before compiling so it always
            // reflects the bytecode the pseudocode was generated from.
            var opcodesHash = item.ComputeOpcodesHash();

            var compiler = new FunctionCompiler(item,
                    fd,
                    container);
            compiler.Compile();

            var rdata = container.GetGlobalData<RuntimeImports>();
            var pseudocodeAttr = new CustomAttribute(rdata.attrPseudocode);
            pseudocodeAttr.ConstructorArguments.Add(
                new(rdata.typeSystem.String, opcodesHash));
            fd.Definition.CustomAttributes.Add(pseudocodeAttr);

            // Trigger a background, non-blocking collection periodically instead
            // of a stop-the-world GC.Collect from a parallel worker.
            if (Interlocked.Increment(ref processedCount) % GcInterval == 0)
            {
                GC.Collect(2, GCCollectionMode.Optimized,
                    blocking: false, compacting: false);
            }
        }
        protected override IReadOnlyList<HlFunction> GetItems( IDataContainer container )
        {
            var functions = container.GetGlobalData<GlobalData>().Code.Functions;
            var filter = container.GetGlobalData<CompileConfig>().PseudocodeFilter;

            HlFunction[] selected;
            if (filter == null)
            {
                selected = functions.ToArray();
            }
            else
            {
                selected = functions
                    .Where(f => filter(container.GetData<MethodDefinition>(f), f))
                    .ToArray();
            }

            // Schedule the largest functions first (longest-processing-time
            // first) so the few huge functions do not form a serial tail.
            Array.Sort(selected, static ( a, b ) => b.Opcodes.Length.CompareTo(a.Opcodes.Length));
            return selected;
        }
    }
}

using HashlinkNET.Compiler.Pseudocode.Data;
using HashlinkNET.Compiler.Steps;
using Mono.Cecil.Cil;

namespace HashlinkNET.Compiler.Pseudocode.Steps.Backend
{
    /// <summary>
    /// Drops the exception table when two protected regions partially overlap.
    /// The CLR requires handlers to be disjoint or fully nested; a partial overlap
    /// makes the JIT fail with "Outer block does not contain all code in inner
    /// handler". Only affected methods lose their handlers.
    /// </summary>
    internal class FixExceptionRegionNestingStep : CompileStep
    {
        public override void Execute( IDataContainer container )
        {
            var gdata = container.GetGlobalData<FuncEmitGlobalData>();
            var body = gdata.Definition.Body;
            var handlers = body.ExceptionHandlers;
            if (handlers.Count < 2)
            {
                return;
            }

            var instructions = body.Instructions;
            int Index( Instruction? ins ) => ins == null ? instructions.Count : instructions.IndexOf(ins);

            (int Start, int End) Span( ExceptionHandler eh )
            {
                var tryStart = Index(eh.TryStart);
                var tryEnd = Index(eh.TryEnd);
                var handlerStart = Index(eh.HandlerStart);
                var handlerEnd = Index(eh.HandlerEnd);
                return (Math.Min(tryStart, handlerStart), Math.Max(tryEnd, handlerEnd));
            }

            for (var i = 0; i < handlers.Count; i++)
            {
                var a = Span(handlers[i]);
                for (var j = i + 1; j < handlers.Count; j++)
                {
                    var b = Span(handlers[j]);
                    var overlap = a.Start < b.End && b.Start < a.End;
                    if (!overlap)
                    {
                        continue;
                    }

                    var aContainsB = a.Start <= b.Start && b.End <= a.End;
                    var bContainsA = b.Start <= a.Start && a.End <= b.End;
                    if (!aContainsB && !bContainsA)
                    {
                        body.ExceptionHandlers.Clear();
                        return;
                    }
                }
            }
        }
    }
}

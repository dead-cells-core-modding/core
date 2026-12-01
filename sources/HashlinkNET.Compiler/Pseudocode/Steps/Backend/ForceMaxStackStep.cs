using HashlinkNET.Compiler.Pseudocode.Data;
using HashlinkNET.Compiler.Steps;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace HashlinkNET.Compiler.Pseudocode.Steps.Backend
{
    /// <summary>
    /// Forces a correct maximum evaluation stack size for functions whose basic
    /// blocks were reordered to keep exception regions contiguous.
    ///
    /// Mono.Cecil recomputes <c>max_stack_size</c> at write time with a linear,
    /// order dependent scan and ignores a pre-set value. To make that scan produce
    /// the real maximum, the method is given a balanced, unreachable tail of
    /// <c>ldnull</c> pushes followed by the same number of <c>pop</c>s sized to the
    /// true maximum stack computed with a control-flow walk.
    /// </summary>
    internal class ForceMaxStackStep : CompileStep
    {
        public override void Execute( IDataContainer container )
        {
            var gdata = container.GetGlobalData<FuncEmitGlobalData>();
            if (gdata.TrapRegions.Count == 0)
            {
                return;
            }

            var md = gdata.Definition;
            var body = md.Body;
            if (body.Instructions.Count == 0)
            {
                return;
            }

            var max = ComputeMaxStack(md, body);
            if (max <= 0)
            {
                return;
            }

            var il = body.GetILProcessor();
            var first = Instruction.Create(OpCodes.Ldnull);

            // The dead tail must not be covered by any protected region.
            foreach (var eh in body.ExceptionHandlers)
            {
                if (eh.TryEnd == null)
                {
                    eh.TryEnd = first;
                }
                if (eh.HandlerEnd == null)
                {
                    eh.HandlerEnd = first;
                }
            }

            il.Append(first);
            for (var i = 1; i < max; i++)
            {
                il.Append(Instruction.Create(OpCodes.Ldnull));
            }
            for (var i = 0; i < max; i++)
            {
                il.Append(Instruction.Create(OpCodes.Pop));
            }

            // The method's final block must still end with a terminator.
            il.Append(Instruction.Create(OpCodes.Ldnull));
            il.Append(Instruction.Create(OpCodes.Throw));
        }

        private static int ComputeMaxStack( MethodDefinition md, MethodBody body )
        {
            var ins = body.Instructions;
            var count = ins.Count;
            var index = new Dictionary<Instruction, int>(count);
            for (var i = 0; i < count; i++)
            {
                index[ins[i]] = i;
            }

            var cap = count + 16;
            var height = new int[count];
            Array.Fill(height, -1);
            var worklist = new Stack<(int Index, int Height)>();
            var max = 0;

            void Seed( int idx, int h )
            {
                if (idx < 0 || idx >= count)
                {
                    return;
                }
                if (h > cap)
                {
                    h = cap;
                }
                if (h <= height[idx])
                {
                    return;
                }
                height[idx] = h;
                worklist.Push((idx, h));
            }

            Seed(0, 0);
            foreach (var eh in body.ExceptionHandlers)
            {
                if (eh.HandlerStart != null &&
                    index.TryGetValue(eh.HandlerStart, out var hs))
                {
                    Seed(hs, 1);
                }
                if (eh.FilterStart != null &&
                    index.TryGetValue(eh.FilterStart, out var fs))
                {
                    Seed(fs, 1);
                }
            }

            while (worklist.Count > 0)
            {
                var (i, h) = worklist.Pop();
                var op = ins[i];

                if (!VerifyStackNeutralityStep.TryGetDelta(md, op, out var delta))
                {
                    if (h > max)
                    {
                        max = h;
                    }
                    continue;
                }

                var next = h + delta;
                if (next < 0)
                {
                    next = 0;
                }
                if (h > max)
                {
                    max = h;
                }
                if (next > max)
                {
                    max = next;
                }

                switch (op.OpCode.FlowControl)
                {
                    case FlowControl.Return:
                    case FlowControl.Throw:
                        break;

                    case FlowControl.Branch:
                        if (op.OpCode.Code is Code.Leave or Code.Leave_S)
                        {
                            if (op.Operand is Instruction lt &&
                                index.TryGetValue(lt, out var lti))
                            {
                                Seed(lti, 0);
                            }
                        }
                        else if (op.Operand is Instruction bt &&
                            index.TryGetValue(bt, out var bti))
                        {
                            Seed(bti, next);
                        }
                        break;

                    case FlowControl.Cond_Branch:
                        if (op.Operand is Instruction[] targets)
                        {
                            foreach (var t in targets)
                            {
                                if (index.TryGetValue(t, out var ti))
                                {
                                    Seed(ti, next);
                                }
                            }
                        }
                        else if (op.Operand is Instruction ct &&
                            index.TryGetValue(ct, out var cti))
                        {
                            Seed(cti, next);
                        }
                        Seed(i + 1, next);
                        break;

                    default:
                        Seed(i + 1, next);
                        break;
                }
            }

            return Math.Min(max, cap);
        }
    }
}

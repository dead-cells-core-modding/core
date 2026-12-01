using HashlinkNET.Compiler.Pseudocode.Data;
using HashlinkNET.Compiler.Steps;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace HashlinkNET.Compiler.Pseudocode.Steps.Backend
{
    /// <summary>
    /// Verifies that every basic block is evaluation-stack neutral: normal blocks
    /// must start and end with an empty stack, and exception-handler blocks must
    /// consume the exception the runtime pushes and also end empty. A block that
    /// leaves a value on the stack would leak it into an unrelated successor (and
    /// also makes Mono.Cecil's linear max-stack estimate depend on block order).
    /// Throws when a violation is found.
    /// </summary>
    internal class VerifyStackNeutralityStep : CompileStep
    {
        public override void Execute( IDataContainer container )
        {
            var gdata = container.GetGlobalData<FuncEmitGlobalData>();
            var md = gdata.Definition;
            var body = md.Body;
            var blocks = container.GetGlobalData<List<IRBasicBlockData>>();
            if (body.Instructions.Count == 0 || blocks.Count == 0)
            {
                return;
            }

            var handlerStarts = new HashSet<Instruction>();
            foreach (var eh in body.ExceptionHandlers)
            {
                if (eh.HandlerStart != null)
                {
                    handlerStarts.Add(eh.HandlerStart);
                }
                if (eh.FilterStart != null)
                {
                    handlerStarts.Add(eh.FilterStart);
                }
            }

            foreach (var bb in blocks)
            {
                var start = bb.startInst;
                var end = bb.endInst;

                // The runtime pushes the caught exception onto the stack before a
                // handler/filter entry, so those blocks start at height 1.
                var height = handlerStarts.Contains(start) ? 1 : 0;

                for (var ins = start; ins != null; ins = ins.Next)
                {
                    if (!TryGetDelta(md, ins, out var delta))
                    {
                        break;
                    }
                    height += delta;
                    if (height < 0)
                    {
                        throw Violation(md, start, ins,
                            $"stack underflow ({height}) at IL_{ins.Offset:x4} {ins.OpCode}");
                    }
                    if (ins == end)
                    {
                        break;
                    }
                }

                if (height != 0)
                {
                    throw Violation(md, start, end,
                        $"block exit stack is {height}, expected 0");
                }
            }
        }

        private static InvalidOperationException Violation(
            MethodDefinition md, Instruction? start, Instruction? at, string message )
        {
            return new InvalidOperationException(
                $"Stack-neutrality check failed in {md.FullName}: {message} " +
                $"(block start IL_{start?.Offset:x4}, at IL_{at?.Offset:x4})");
        }

        internal static bool TryGetDelta( MethodDefinition md, Instruction ins, out int delta )
        {
            var code = ins.OpCode.Code;

            if (code is Code.Call or Code.Callvirt or Code.Newobj or Code.Calli)
            {
                int args;
                bool hasThis;
                bool returnsValue;

                if (code == Code.Calli)
                {
                    if (ins.Operand is not CallSite cs)
                    {
                        delta = 0;
                        return false;
                    }
                    args = cs.Parameters.Count;
                    hasThis = cs.HasThis;
                    returnsValue = cs.ReturnType.MetadataType != MetadataType.Void;
                }
                else
                {
                    if (ins.Operand is not MethodReference mr)
                    {
                        delta = 0;
                        return false;
                    }
                    args = mr.Parameters.Count;
                    hasThis = mr.HasThis;
                    returnsValue = mr.ReturnType.MetadataType != MetadataType.Void;
                }

                if (code == Code.Newobj)
                {
                    // pops the ctor arguments, pushes the new object
                    delta = 1 - args;
                    return true;
                }

                var pop = args + (hasThis ? 1 : 0) + (code == Code.Calli ? 1 : 0);
                var push = returnsValue ? 1 : 0;
                delta = push - pop;
                return true;
            }

            if (code == Code.Ret)
            {
                delta = md.ReturnType.MetadataType == MetadataType.Void ? 0 : -1;
                return true;
            }

            var popDelta = PopDelta(ins.OpCode.StackBehaviourPop);
            var pushDelta = PushDelta(ins.OpCode.StackBehaviourPush);
            if (popDelta < 0 || pushDelta < 0)
            {
                delta = 0;
                return false;
            }

            delta = pushDelta - popDelta;
            return true;
        }

        private static int PushDelta( StackBehaviour push )
        {
            return push switch
            {
                StackBehaviour.Push0 => 0,
                StackBehaviour.Push1_push1 => 2,
                StackBehaviour.Push1 or StackBehaviour.Pushi or StackBehaviour.Pushi8 or
                StackBehaviour.Pushr4 or StackBehaviour.Pushr8 or StackBehaviour.Pushref => 1,
                _ => -1,
            };
        }

        private static int PopDelta( StackBehaviour pop )
        {
            return pop switch
            {
                StackBehaviour.Pop0 => 0,
                StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
                StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or
                StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8 or
                StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or
                StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi => 2,
                StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or
                StackBehaviour.Popref_popi_popi8 or StackBehaviour.Popref_popi_popr4 or
                StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref => 3,
                _ => -1,
            };
        }
    }
}


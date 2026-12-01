using HashlinkNET.Bytecode;
using HashlinkNET.Compiler.Pseudocode.Data;
using HashlinkNET.Compiler.Steps;

namespace HashlinkNET.Compiler.Pseudocode.Steps
{
    class SplitBasicBlocksStep : CompileStep
    {
        public override void Execute( IDataContainer container )
        {
            var gdata = container.GetGlobalData<FuncEmitGlobalData>();
            var f = gdata.Function;
            var opcodes = f.Opcodes;
            var bb = gdata.HlBasicBlocks;

            if (opcodes.Length == 0)
            {
                return;
            }

            // Mark block boundaries in a bitset: naturally deduplicated and
            // already in ascending order, avoiding the HashSet + LINQ sort.
            var isBoundary = new bool[opcodes.Length + 1];

            void Mark( int idx )
            {
                if ((uint)idx <= (uint)opcodes.Length)
                {
                    isBoundary[idx] = true;
                }
            }

            for (var i = 0; i < opcodes.Length; i++)
            {
                var op = opcodes[i];
                var next_ops = i + 1;
                if (
                    op.Kind <= HlOpcodeKind.JAlways && op.Kind >= HlOpcodeKind.JTrue
                    )
                {
                    //Basic Block Start
                    Mark(next_ops + op.Parameters[^1]);
                    //Basic Block End
                    Mark(next_ops);
                }
                else if (op.Kind == HlOpcodeKind.Label)
                {
                    //Basic Block Start
                    Mark(next_ops);
                }
                else if (op.Kind == HlOpcodeKind.Ret || op.Kind == HlOpcodeKind.Throw ||
                    op.Kind == HlOpcodeKind.EndTrap)
                {
                    //Basic Block End
                    Mark(next_ops);
                }
                else if (op.Kind == HlOpcodeKind.Switch)
                {
                    //Basic Block Start
                    for (var j = 0; j < op.Parameters[1]; j++)
                    {
                        Mark(next_ops + op.Parameters[3 + j]);
                    }
                    //Basic Block End
                    Mark(next_ops);
                }
                else if (op.Kind == HlOpcodeKind.Trap)
                {
                    // Catch handler entry is a basic block start;
                    // the instruction after trap is also a BB start
                    // (try body begins here, must be a clean boundary
                    //  for exception handler TryStart).
                    Mark(next_ops + op.Parameters[^1]);
                    Mark(next_ops);
                }
                else if (op.Kind == HlOpcodeKind.Catch)
                {
                    // Catch opcode itself marks a basic block start
                    Mark(next_ops);
                }
            }

            var start = 0;
            var bbLookup = new Dictionary<int, HlBasicBlockData>();
            for (var v = 0; v <= opcodes.Length; v++)
            {
                if (!isBoundary[v])
                {
                    continue;
                }
                if (v >= opcodes.Length)
                {
                    break;
                }
                if (v == start)
                {
                    continue;
                }
                var bbd = new HlBasicBlockData()
                {
                    opcodeStart = start,
                    opcodes = new Memory<HlOpcode>(opcodes, start, v - start),
                    function = f
                };
                bb.Add(bbd);
                bbLookup.Add(start, bbd);
                start = v;
            }
            if (start != opcodes.Length)
            {
                var bbd = new HlBasicBlockData()
                {
                    opcodeStart = start,
                    opcodes = new Memory<HlOpcode>(opcodes, start, opcodes.Length - start),
                    function = f
                };
                bb.Add(bbd);
                bbLookup.Add(start, bbd);
            }

            for (var i = 0; i < bb.Count; i++)
            {
                var bbd = bb[i];

                var lastCode = bbd.opcodes.Span[^1];
                var jmpNext = bbd.opcodeStart + bbd.opcodes.Length;
                if (lastCode.Kind != HlOpcodeKind.JAlways &&
                    lastCode.Kind != HlOpcodeKind.Ret &&
                    lastCode.Kind != HlOpcodeKind.Throw &&
                    i != bb.Count - 1)
                {
                    var target = bb[i + 1];
                    bbd.transitions.Add(
                        new(target, lastCode, TransitionKind.Default)
                        );
                }
                if (lastCode.Kind == HlOpcodeKind.Switch)
                {
                    for (var j = 0; j < lastCode.Parameters[1]; j++)
                    {
                        var target = bbLookup[jmpNext + lastCode.Parameters[3 + j]];
                        bbd.transitions.Add(
                            new(target, lastCode, TransitionKind.Conditional)
                            );
                    }
                }
                if (lastCode.Kind >= HlOpcodeKind.JTrue &&
                    lastCode.Kind <= HlOpcodeKind.JAlways)
                {
                    var target = bbLookup[jmpNext + lastCode.Parameters[^1]];
                    bbd.transitions.Add(
                        new(
                            target, lastCode,
                            lastCode.Kind == HlOpcodeKind.JAlways ?
                                TransitionKind.Default : TransitionKind.Conditional
                            )
                        );
                }
            }

            // Second pass: detect trap-catch regions using a stack-based pairing
            DetectTrapRegions(container, f, bb, bbLookup);
        }

        private static void DetectTrapRegions(
            IDataContainer container,
            HlFunction f,
            List<HlBasicBlockData> bb,
            Dictionary<int, HlBasicBlockData> bbLookup )
        {
            var gdata = container.GetGlobalData<FuncEmitGlobalData>();
            var opcodes = f.Opcodes;
            if (opcodes.Length == 0)
            {
                return;
            }

            // Hashlink layout (hashlink/jit_emit.c OTrap):
            //
            //   trap E, @catch          ; push trap
            //   catch g1 / catch g2 ... ; modern metadata only (HLB >= v?, hl-ver >= 1.16),
            //                           ; emitted right after the trap
            //   <try body>
            //   endtrap <true>          ; closes the try body (only ONE endtrap per trap)
            //   jump @end               ; optional jump over the handler
            //   @catch:                 ; handler entry = trapPos + 1 + offset
            //   <handler>               ; does its own type checks / may rethrow
            //   @end:
            //
            // `endtrap <false>` is emitted by Haxe before return/break/continue to
            // unwind the trap. Those are path-local and must NOT be treated as the
            // end of the protected region. There is no second endtrap that closes
            // the handler; the handler extent has to be derived from control flow.
            var trapStack = new Stack<(int trapOpIdx, int offset)>();

            foreach (var bbd in bb)
            {
                var ops = bbd.opcodes.Span;
                for (int oi = 0; oi < ops.Length; oi++)
                {
                    var op = ops[oi];
                    int opGlobalIdx = bbd.opcodeStart + oi;

                    if (op.Kind == HlOpcodeKind.Trap)
                    {
                        trapStack.Push((opGlobalIdx, op.Parameters[^1]));
                    }
                    else if (op.Kind == HlOpcodeKind.EndTrap)
                    {
                        // The bool payload is serialized as the single opcode argument:
                        // 1 = natural end of try body, 0 = early unwind.
                        var isUnwind = op.Parameters.Length > 0 && op.Parameters[0] == 0;
                        if (isUnwind || trapStack.Count == 0)
                        {
                            continue;
                        }

                        var (trapPos, offset) = trapStack.Pop();
                        int handlerPos = trapPos + 1 + offset;
                        if (handlerPos <= opGlobalIdx || handlerPos >= opcodes.Length)
                        {
                            continue;
                        }

                        // The try body begins after the Trap and any modern Catch
                        // metadata opcodes that immediately follow it.
                        int tryStartPos = trapPos + 1;
                        while (tryStartPos < handlerPos &&
                               tryStartPos < opcodes.Length &&
                               opcodes[tryStartPos].Kind == HlOpcodeKind.Catch)
                        {
                            tryStartPos++;
                        }

                        var (handlerEndPos, jumpOver) = ComputeHandlerEnd(
                            opcodes, opGlobalIdx, handlerPos);
                        // Fall-through layout: if the try body's normal flow can
                        // reach the trailing EndTrap(true), it also falls straight
                        // into the handler, which therefore doubles as the normal
                        // continuation. Such a handler must be synthesized as an
                        // empty catch instead of being treated as a real handler.
                        var handlerIsContinuation = !jumpOver &&
                            IsReachable(opcodes, tryStartPos, opGlobalIdx);

                        gdata.TrapRegions.Add(new TrapRegionData
                        {
                            ExceptionRegIndex = opcodes[trapPos].Parameters[0],
                            TrapOpcodePosition = trapPos,
                            TryStartPosition = tryStartPos,
                            CatchHandlerPosition = handlerPos,
                            TryEndPosition = opGlobalIdx,
                            HandlerEndPosition = handlerEndPos,
                            HandlerIsContinuation = handlerIsContinuation,
                        });
                    }
                }
            }
        }

        private static (int End, bool JumpOver) ComputeHandlerEnd(
            HlOpcode[] opcodes, int tryEndPos, int handlerPos )
        {
            int afterEnd = tryEndPos + 1;
            int limit = Math.Min(handlerPos, opcodes.Length);

            // Classic layout: `endtrap; jump @end; @catch: ...` — the forward
            // unconditional jump between the try end and the handler skips the
            // handler, so its target is the (exclusive) handler end.
            for (var j = Math.Max(afterEnd, 0); j < limit; j++)
            {
                if (opcodes[j].Kind != HlOpcodeKind.JAlways)
                {
                    continue;
                }
                var target = j + 1 + opcodes[j].Parameters[0];
                if (target >= handlerPos && target > j && target <= opcodes.Length)
                {
                    return (target, true);
                }
            }

            // Fall-through layout: the handler starts right after the endtrap and
            // shares its code with the normal continuation. Derive the extent from
            // the instructions reachable from the handler entry, ignoring exits
            // that leave the handler (backward jumps / terminators).
            return (ComputeReachableEnd(opcodes, handlerPos), false);
        }

        /// <summary>
        /// Returns <see langword="true"/> when <paramref name="to"/> is reachable
        /// from <paramref name="from"/> following normal control flow (explicit
        /// jumps/fall-through). Exception edges are not modelled.
        /// </summary>
        private static bool IsReachable( HlOpcode[] opcodes, int from, int to )
        {
            if (from < 0 || from >= opcodes.Length)
            {
                return false;
            }

            var visited = new bool[opcodes.Length];
            var worklist = new Stack<int>();
            worklist.Push(from);

            while (worklist.Count > 0)
            {
                var i = worklist.Pop();
                if (i < 0 || i >= opcodes.Length || visited[i])
                {
                    continue;
                }
                if (i == to)
                {
                    return true;
                }
                visited[i] = true;

                var op = opcodes[i];
                switch (op.Kind)
                {
                    case HlOpcodeKind.Ret:
                    case HlOpcodeKind.Throw:
                    case HlOpcodeKind.Rethrow:
                        break;
                    case HlOpcodeKind.JAlways:
                        worklist.Push(i + 1 + op.Parameters[^1]);
                        break;
                    case HlOpcodeKind.JTrue:
                    case HlOpcodeKind.JFalse:
                    case HlOpcodeKind.JNull:
                    case HlOpcodeKind.JNotNull:
                    case HlOpcodeKind.JSLt:
                    case HlOpcodeKind.JSGte:
                    case HlOpcodeKind.JSGt:
                    case HlOpcodeKind.JSLte:
                    case HlOpcodeKind.JULt:
                    case HlOpcodeKind.JUGte:
                    case HlOpcodeKind.JNotLt:
                    case HlOpcodeKind.JNotGte:
                    case HlOpcodeKind.JEq:
                    case HlOpcodeKind.JNotEq:
                        worklist.Push(i + 1);
                        worklist.Push(i + 1 + op.Parameters[^1]);
                        break;
                    case HlOpcodeKind.Switch:
                        worklist.Push(i + 1);
                        var n = op.Parameters[1];
                        for (var k = 0; k < n; k++)
                        {
                            worklist.Push(i + 1 + op.Parameters[3 + k]);
                        }
                        break;
                    default:
                        worklist.Push(i + 1);
                        break;
                }
            }

            return false;
        }

        private static int ComputeReachableEnd( HlOpcode[] opcodes, int start )
        {
            var count = opcodes.Length;
            if (start < 0)
            {
                return 0;
            }
            if (start >= count)
            {
                return count;
            }

            var visited = new bool[count];
            var worklist = new Stack<int>();
            worklist.Push(start);
            var max = start;

            while (worklist.Count > 0)
            {
                var i = worklist.Pop();
                if (i < start || i >= count || visited[i])
                {
                    continue;
                }
                visited[i] = true;
                if (i > max)
                {
                    max = i;
                }

                var op = opcodes[i];
                switch (op.Kind)
                {
                    case HlOpcodeKind.Ret:
                    case HlOpcodeKind.Throw:
                    case HlOpcodeKind.Rethrow:
                        break;

                    case HlOpcodeKind.JAlways:
                        Push(i + 1 + op.Parameters[^1]);
                        break;

                    case HlOpcodeKind.JTrue:
                    case HlOpcodeKind.JFalse:
                    case HlOpcodeKind.JNull:
                    case HlOpcodeKind.JNotNull:
                        Push(i + 1);
                        Push(i + 1 + op.Parameters[^1]);
                        break;

                    case HlOpcodeKind.JSLt:
                    case HlOpcodeKind.JSGte:
                    case HlOpcodeKind.JSGt:
                    case HlOpcodeKind.JSLte:
                    case HlOpcodeKind.JULt:
                    case HlOpcodeKind.JUGte:
                    case HlOpcodeKind.JNotLt:
                    case HlOpcodeKind.JNotGte:
                    case HlOpcodeKind.JEq:
                    case HlOpcodeKind.JNotEq:
                        Push(i + 1);
                        Push(i + 1 + op.Parameters[^1]);
                        break;

                    case HlOpcodeKind.Switch:
                        Push(i + 1);
                        var n = op.Parameters[1];
                        for (var k = 0; k < n; k++)
                        {
                            Push(i + 1 + op.Parameters[3 + k]);
                        }
                        break;

                    default:
                        Push(i + 1);
                        break;
                }
            }

            return max + 1;

            void Push( int target )
            {
                if (target >= start && target < count)
                {
                    worklist.Push(target);
                }
            }
        }
    }
}

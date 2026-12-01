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

            // Basic blocks reachable through normal control flow (transitions do
            // not include trap/exception edges). Handler size is derived from this
            // set: a handler only owns blocks that normal code cannot reach, and it
            // ends where control rejoins a normally-reachable block.
            var normalReachable = new HashSet<int>();
            if (bb.Count > 0)
            {
                var worklist = new Stack<HlBasicBlockData>();
                worklist.Push(bb[0]);
                while (worklist.Count > 0)
                {
                    var block = worklist.Pop();
                    if (!normalReachable.Add(block.opcodeStart))
                    {
                        continue;
                    }
                    foreach (var transition in block.transitions)
                    {
                        worklist.Push(transition.Target);
                    }
                }
            }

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

                        HlBasicBlockData? handlerBB = null;
                        if (!bbLookup.TryGetValue(handlerPos, out handlerBB))
                        {
                            handlerBB = bb.FirstOrDefault(b =>
                                b.opcodeStart <= handlerPos &&
                                handlerPos < b.opcodeStart + b.opcodes.Length);
                        }

                        // If normal flow reaches the handler entry, the handler code
                        // is really the normal continuation (fall-through layout) and
                        // must be represented with a synthesized catch.
                        var handlerIsContinuation = handlerBB != null &&
                            normalReachable.Contains(handlerBB.opcodeStart);

                        var handlerEndPos = handlerPos;
                        if (!handlerIsContinuation && handlerBB != null)
                        {
                            handlerEndPos = ComputeHandlerEndReach(
                                handlerBB, handlerPos, normalReachable);
                        }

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

        private static int ComputeHandlerEndReach(
            HlBasicBlockData handlerBB, int handlerPos, HashSet<int> normalReachable )
        {
            var visited = new HashSet<int>();
            var worklist = new Stack<HlBasicBlockData>();
            worklist.Push(handlerBB);
            var join = int.MaxValue;
            var maxEnd = handlerPos;

            while (worklist.Count > 0)
            {
                var block = worklist.Pop();
                if (!visited.Add(block.opcodeStart))
                {
                    continue;
                }

                // Reaching normally-reachable code means the handler is done; the
                // join block itself is outside the handler.
                if (block.opcodeStart != handlerBB.opcodeStart &&
                    normalReachable.Contains(block.opcodeStart))
                {
                    if (block.opcodeStart > handlerPos && block.opcodeStart < join)
                    {
                        join = block.opcodeStart;
                    }
                    continue;
                }

                var end = block.opcodeStart + block.opcodes.Length;
                if (end > maxEnd)
                {
                    maxEnd = end;
                }
                foreach (var transition in block.transitions)
                {
                    worklist.Push(transition.Target);
                }
            }

            return join != int.MaxValue ? join : maxEnd;
        }
    }
}

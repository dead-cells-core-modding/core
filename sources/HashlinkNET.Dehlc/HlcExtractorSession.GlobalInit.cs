namespace HashlinkNET.Dehlc;

internal sealed partial class HlcExtractorSession
{
    private List<ulong> DecodeRoots()
    {
        var fn = Need("hl_init_roots");
        var regs = new Registers();
        var roots = new List<ulong>();
        var end = fn.Value + fn.Size;
        for (var pc = fn.Value; pc + 4 <= end; pc += 4)
        {
            var ins = Arm64Decoder.Decode(ReadUInt32(pc), pc);
            if (TryApplyRegisters(regs, ins))
            {
                continue;
            }

            switch (ins.Kind)
            {
                case Arm64Kind.Bl:
                    if (PltSymbol((ulong)ins.Immediate) == "hl_add_root" && regs.Values.TryGetValue(0, out var gv))
                    {
                        roots.Add(gv);
                    }

                    regs.ClearCaller();
                    break;
                case Arm64Kind.Blr:
                    regs.ClearCaller();
                    break;
                case Arm64Kind.B:
                case Arm64Kind.Br:
                case Arm64Kind.Ret:
                    regs.ClearAll();
                    break;
                default:
                    ClearWritten(ins, regs);
                    break;
            }
        }
        return roots;
    }

    private Dictionary<string, ulong> DecodeEnumInit()
    {
        var fn = Need("fun$init");
        var regs = new Registers();
        var records = new Dictionary<string, ulong>(StringComparer.Ordinal);
        var end = fn.Value + fn.Size;
        for (var pc = fn.Value; pc + 4 <= end; pc += 4)
        {
            var ins = Arm64Decoder.Decode(ReadUInt32(pc), pc);
            if (TryApplyRegisters(regs, ins))
            {
                continue;
            }

            switch (ins.Kind)
            {
                case Arm64Kind.Store:
                    if (regs.Symbols.TryGetValue(ins.Rn, out var gsym) &&
                        gsym.StartsWith("g$", StringComparison.Ordinal) &&
                        regs.Tags.TryGetValue(ins.Rd, out var storedType))
                    {
                        records[gsym] = storedType;
                    }

                    break;
                case Arm64Kind.Bl:
                {
                    ulong? castT = null;
                    if (PltSymbol((ulong)ins.Immediate) == "hl_dyn_castp" &&
                        regs.Values.TryGetValue(2, out var target))
                    {
                        castT = target;
                    }

                    regs.ClearCaller();
                    if (castT != null)
                    {
                        regs.Tags[0] = castT.Value;
                    }

                    break;
                }
                case Arm64Kind.Blr:
                case Arm64Kind.B:
                case Arm64Kind.Br:
                case Arm64Kind.Ret:
                    regs.ClearCaller();
                    break;
                default:
                    ClearWritten(ins, regs);
                    break;
            }
        }
        return records;
    }
}


namespace HashlinkNET.Dehlc;

internal sealed partial class HlcExtractorSession
{
    // ---------------------------------------------------------------- wiring

    private void DecodeWiring(string fnName)
    {
        var fn = Need(fnName);
        var regs = new Registers();
        var end = fn.Value + fn.Size;
        for (var pc = fn.Value; pc + 4 <= end; pc += 4)
        {
            var ins = Arm64Decoder.Decode(ReadUInt32(pc), pc);
            if (TryApplyRegisters(regs, ins))
            {
                continue;
            }

            var handled = false;
            switch (ins.Kind)
            {
                case Arm64Kind.Store:
                    if (regs.Symbols.ContainsKey(ins.Rn) && regs.Values.TryGetValue(ins.Rd, out var srcVal))
                    {
                        if (ins.Immediate == 8)
                        {
                            _init[regs.Values[ins.Rn]] = srcVal;
                        }

                        handled = true;
                    }
                    else if (regs.Values.TryGetValue(ins.Rn, out var payloadAddr) &&
                             regs.Values.TryGetValue(ins.Rd, out var srcVal2) &&
                             ins.Immediate is 0x18 or 0x38)
                    {
                        _globalLinks.Add((payloadAddr, srcVal2, regs.Symbols.GetValueOrDefault(ins.Rd)));
                        handled = true;
                    }
                    break;
                case Arm64Kind.StorePair:
                    if (regs.Values.TryGetValue(ins.Rn, out var stpPayload) &&
                        regs.Values.TryGetValue(ins.Rd, out var stpSrc) &&
                        ins.Immediate is 0x18 or 0x38)
                    {
                        _globalLinks.Add((stpPayload, stpSrc, regs.Symbols.GetValueOrDefault(ins.Rd)));
                    }

                    handled = true;
                    break;
                case Arm64Kind.B:
                    if (_stubs.TryGetValue((ulong)ins.Immediate, out var stub) &&
                        regs.Pages.TryGetValue(stub.Reg, out var stubPage))
                    {
                        var v = Resolve(stubPage + (ulong)stub.Disp);
                        regs.Values[stub.Reg] = v.Value;
                        if (v.Symbol != null)
                        {
                            regs.Symbols[stub.Reg] = v.Symbol;
                        }
                        else
                        {
                            regs.Symbols.Remove(stub.Reg);
                        }

                        handled = true;
                    }
                    break;
                case Arm64Kind.Bl:
                case Arm64Kind.Blr:
                    regs.ClearCaller();
                    handled = true;
                    break;
            }
            if (!handled)
            {
                ClearWritten(ins, regs);
            }
        }
        Log($"{fnName}: {_init.Count} type payloads, {_globalLinks.Count} global links");
    }
}


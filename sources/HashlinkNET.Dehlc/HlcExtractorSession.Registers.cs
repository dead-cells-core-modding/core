namespace HashlinkNET.Dehlc;

internal sealed partial class HlcExtractorSession
{
    private sealed class Registers
    {
        public readonly Dictionary<int, ulong> Pages = new();
        public readonly Dictionary<int, ulong> Values = new();
        public readonly Dictionary<int, string> Symbols = new();
        public readonly Dictionary<int, ulong> Tags = new();

        public void Clear(int register)
        {
            Pages.Remove(register);
            Values.Remove(register);
            Symbols.Remove(register);
            Tags.Remove(register);
        }

        public void ClearCaller()
        {
            for (var r = 0; r <= 18; r++)
            {
                Clear(r);
            }

            Clear(30);
        }

        public void ClearAll()
        {
            Pages.Clear();
            Values.Clear();
            Symbols.Clear();
            Tags.Clear();
        }

        public void Copy(int src, int dst)
        {
            Copy(Pages, src, dst);
            Copy(Values, src, dst);
            Copy(Symbols, src, dst);
            Copy(Tags, src, dst);
        }

        private static void Copy<T>(Dictionary<int, T> values, int src, int dst)
        {
            if (values.TryGetValue(src, out var value))
            {
                values[dst] = value;
            }
            else
            {
                values.Remove(dst);
            }
        }
    }

    private static void ClearWritten(DecodedInsn ins, Registers regs)
    {
        switch (ins.Kind)
        {
            case Arm64Kind.Adrp:
            case Arm64Kind.WriteRd:
            case Arm64Kind.AddImmediate:
            case Arm64Kind.Load:
            case Arm64Kind.MovReg:
                if (ins.Rd != 31)
                {
                    regs.Clear(ins.Rd);
                }

                break;
            case Arm64Kind.LoadPair:
                if (ins.Rd != 31)
                {
                    regs.Clear(ins.Rd);
                }

                if (ins.Rt2 != 31)
                {
                    regs.Clear(ins.Rt2);
                }

                if (ins.WriteBack && ins.Rn != 31)
                {
                    regs.Clear(ins.Rn);
                }

                break;
        }
    }

    private bool TryApplyRegisters(Registers regs, DecodedInsn ins)
    {
        switch (ins.Kind)
        {
            case Arm64Kind.Adrp:
                regs.Pages[ins.Rd] = (ulong)ins.Immediate;
                regs.Values.Remove(ins.Rd);
                regs.Symbols.Remove(ins.Rd);
                regs.Tags.Remove(ins.Rd);
                return true;
            case Arm64Kind.AddImmediate:
                if (!ins.Is64 || !regs.Pages.TryGetValue(ins.Rn, out var page))
                {
                    return false;
                }

                regs.Values[ins.Rd] = page + (ulong)ins.Immediate;
                regs.Symbols.Remove(ins.Rd);
                regs.Tags.Remove(ins.Rd);
                return true;
            case Arm64Kind.Load:
            {
                if (!ins.Is64)
                {
                    return false;
                }

                ulong slot;
                if (ins.IsLiteral)
                {
                    slot = (ulong)ins.Immediate;
                }
                else if (regs.Pages.TryGetValue(ins.Rn, out var basePage))
                {
                    slot = basePage + (ulong)ins.Immediate;
                }
                else
                {
                    return false;
                }

                var (value, symbol) = Resolve(slot);
                regs.Values[ins.Rd] = value;
                if (symbol != null)
                {
                    regs.Symbols[ins.Rd] = symbol;
                }
                else
                {
                    regs.Symbols.Remove(ins.Rd);
                }

                regs.Tags.Remove(ins.Rd);
                return true;
            }
            case Arm64Kind.MovReg:
                regs.Copy(ins.Rn, ins.Rd);
                return true;
            default:
                return false;
        }
    }
}

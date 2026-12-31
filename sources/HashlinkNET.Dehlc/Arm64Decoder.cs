namespace HashlinkNET.Dehlc;

internal enum Arm64Kind
{
    Other,
    Adrp,
    AddImmediate,
    WriteRd,
    Load,
    Store,
    LoadPair,
    StorePair,
    MovReg,
    CmpReg,
    AddReg,
    SubImmediate,
    Bl,
    Blr,
    B,
    Ret,
    Br
}

/// <summary>Decoded AArch64 instruction: just the pieces the metadata tracker needs.</summary>
internal readonly struct DecodedInsn
{
    public Arm64Kind Kind { get; init; }
    public int Rd { get; init; }
    public int Rn { get; init; }
    public int Rt2 { get; init; }
    public long Immediate { get; init; }
    public bool Is64 { get; init; }
    public bool IsLiteral { get; init; }
    public bool WriteBack { get; init; }
    public int Size { get; init; }
}

/// <summary>
/// Small hand-written AArch64 decoder for the instructions that appear in the
/// hlc-generated type/global initialisation functions. No native disassembler library
/// is required. Instructions it does not know decode as <see cref="Arm64Kind.Other"/>.
/// </summary>
internal static class Arm64Decoder
{
    private static long Sext(long value, int bits)
    {
        var shift = 64 - bits;
        return (value << shift) >> shift;
    }

    private static DecodedInsn WriteRd(uint w) =>
        new() { Kind = Arm64Kind.WriteRd, Rd = (int)(w & 31), Is64 = (w >> 31) != 0 };

    public static DecodedInsn Decode(uint w, ulong pc)
    {
        // ADRP
        if ((w & 0x9F000000) == 0x90000000)
        {
            var immlo = (w >> 29) & 3u;
            var immhi = (w >> 5) & 0x7FFFFu;
            var imm = Sext(((long)immhi << 2) | immlo, 21) << 12;
            return new DecodedInsn
            {
                Kind = Arm64Kind.Adrp,
                Rd = (int)(w & 31),
                Immediate = (long)(pc & ~0xFFFUL) + imm
            };
        }

        // ADD (immediate) and SUB/ADDS/SUBS (immediate)
        if ((w & 0x1F800000) == 0x11000000)
        {
            var is64 = (w >> 31) != 0;
            var sub = ((w >> 30) & 1) != 0;
            var setFlags = ((w >> 29) & 1) != 0;
            var rd = (int)(w & 31);
            var rn = (int)((w >> 5) & 31);
            if (setFlags && rd == 31)
            {
                return default; // CMP/CMN
            }

            var imm = (long)((w >> 10) & 0xFFF) << ((((w >> 22) & 1) != 0) ? 12 : 0);
            if (sub && !setFlags)
            {
                return new DecodedInsn
                {
                    Kind = Arm64Kind.SubImmediate,
                    Rd = rd,
                    Rn = rn,
                    Immediate = imm,
                    Is64 = is64
                };
            }
            if (!sub && !setFlags)
            {
                return new DecodedInsn
                {
                    Kind = Arm64Kind.AddImmediate,
                    Rd = rd,
                    Rn = rn,
                    Immediate = imm,
                    Is64 = is64
                };
            }
            return new DecodedInsn { Kind = Arm64Kind.WriteRd, Rd = rd, Is64 = is64 };
        }

        // MOVZ / MOVN / MOVK
        if ((w & 0x1F800000) == 0x12800000)
        {
            return WriteRd(w);
        }

        // Logical immediate (AND/ORR/EOR/ANDS)
        if ((w & 0x1F800000) == 0x12000000)
        {
            var opc = (w >> 29) & 3u;
            var rd = (int)(w & 31);
            if (opc == 3 && rd == 31)
            {
                return default; // TST
            }

            return WriteRd(w);
        }

        // Bitfield (SBFM/BFM/UBFM)
        if ((w & 0x1F800000) == 0x13000000)
        {
            if ((w & 31) == 31)
            {
                return default;
            }

            return WriteRd(w);
        }

        // ADD/SUB (shifted register)
        if ((w & 0x1F000000) == 0x0B000000)
        {
            var setFlags = ((w >> 29) & 1) != 0;
            var sub = ((w >> 30) & 1) != 0;
            var rd = (int)(w & 31);
            var rn = (int)((w >> 5) & 31);
            var rm = (int)((w >> 16) & 31);
            if (setFlags && rd == 31)
            {
                if (sub)
                {
                    return new DecodedInsn
                    {
                        Kind = Arm64Kind.CmpReg,
                        Rn = rn,
                        Rt2 = rm,
                        Is64 = (w >> 31) != 0
                    };
                }
                return default; // CMN
            }
            if (!sub && !setFlags)
            {
                return new DecodedInsn
                {
                    Kind = Arm64Kind.AddReg,
                    Rd = rd,
                    Rn = rn,
                    Rt2 = rm,
                    Immediate = (w >> 10) & 0x3F,
                    Is64 = (w >> 31) != 0
                };
            }

            return WriteRd(w);
        }

        // Logical (shifted register), including `mov xD, xM` (ORR Xd, XZR, Xm)
        if ((w & 0x1F000000) == 0x0A000000)
        {
            var opc = (w >> 29) & 3u;
            var n = (w >> 21) & 1u;
            var shift = (w >> 22) & 3u;
            var imm6 = (w >> 10) & 0x3Fu;
            var rn = (int)((w >> 5) & 31);
            var rd = (int)(w & 31);
            if (n == 0 && shift == 0 && imm6 == 0 && rn == 31 && opc == 1)
            {
                return new DecodedInsn
                {
                    Kind = Arm64Kind.MovReg,
                    Rd = rd,
                    Rn = (int)((w >> 16) & 31),
                    Is64 = (w >> 31) != 0
                };
            }
            if (opc == 3 && rd == 31)
            {
                return default; // TST
            }

            return WriteRd(w);
        }

        // CSEL / CSINC / CSINV / CSNEG (CSET, CINC, ...)
        if ((w & 0x1FE00000) == 0x1A800000)
        {
            return WriteRd(w);
        }

        // MADD / MSUB (UMADDL, SMSUBL, MUL, ...)
        if ((w & 0x1F000000) == 0x1B000000)
        {
            return WriteRd(w);
        }

        // MRS
        if ((w & 0xFFF00000) == 0xD5300000)
        {
            return WriteRd(w);
        }

        // LDR/STR (immediate, unsigned offset): bits 29:24 = 111001
        if ((w & 0x3F000000) == 0x39000000)
        {
            return DecodeLoadStore(w, unscaled: false);
        }

        // LDUR/STUR (unscaled immediate): bits 29:24 = 111000, imm9, op2 = 00
        if ((w & 0x3F200C00) == 0x38000000)
        {
            return DecodeLoadStore(w, unscaled: true);
        }

        // LDR (literal): bits 29:24 = 011000 (V=0)
        if ((w & 0x3F000000) == 0x18000000)
        {
            return DecodeLiteralLoad(w, pc);
        }

        // LDP/STP (integer, immediate offset / pre / post / no-allocate): bits 29:27 = 101, V = 0
        if ((w & 0x3A000000) == 0x28000000 && (w & 0x04000000) == 0)
        {
            return DecodePair(w);
        }

        // BL / B
        if ((w & 0xFC000000) == 0x94000000)
        {
            return new DecodedInsn
            {
                Kind = Arm64Kind.Bl,
                Immediate = (long)pc + (Sext(w & 0x03FFFFFF, 26) << 2)
            };
        }
        if ((w & 0xFC000000) == 0x14000000)
        {
            return new DecodedInsn
            {
                Kind = Arm64Kind.B,
                Immediate = (long)pc + (Sext(w & 0x03FFFFFF, 26) << 2)
            };
        }
        if ((w & 0xFFFFFC1F) == 0xD63F0000)
        {
            return new DecodedInsn { Kind = Arm64Kind.Blr, Rd = (int)((w >> 5) & 31) };
        }

        if ((w & 0xFFFFFC1F) == 0xD65F0000)
        {
            return new DecodedInsn { Kind = Arm64Kind.Ret, Rd = (int)((w >> 5) & 31) };
        }

        if ((w & 0xFFFFFC1F) == 0xD61F0000)
        {
            return new DecodedInsn { Kind = Arm64Kind.Br, Rd = (int)((w >> 5) & 31) };
        }

        return default;
    }

    private static DecodedInsn DecodeLoadStore(uint w, bool unscaled)
    {
        var size = (int)((w >> 30) & 3);
        var opc = (int)((w >> 22) & 3);
        var rt = (int)(w & 31);
        var rn = (int)((w >> 5) & 31);
        if (size == 3 && opc == 2)
        {
            return default; // PRFM
        }

        var isLoad = opc != 0;
        var is64 = size == 3 || (opc == 2 && size == 2); // LDR X / LDRSW X
        var disp = unscaled ? Sext((w >> 12) & 0x1FF, 9) : (long)((w >> 10) & 0xFFF) << size;
        return new DecodedInsn
        {
            Kind = isLoad ? Arm64Kind.Load : Arm64Kind.Store,
            Rd = rt,
            Rn = rn,
            Immediate = disp,
            Is64 = is64,
            Size = 1 << size
        };
    }

    private static DecodedInsn DecodeLiteralLoad(uint w, ulong pc)
    {
        var opc = (int)((w >> 30) & 3);
        if (opc == 3)
        {
            return default; // PRFM
        }

        var imm19 = Sext((w >> 5) & 0x7FFFF, 19) << 2;
        return new DecodedInsn
        {
            Kind = Arm64Kind.Load,
            Rd = (int)(w & 31),
            Rn = -1,
            Immediate = (long)pc + imm19,
            IsLiteral = true,
            Is64 = opc is 1 or 2,
            Size = opc == 0 ? 4 : 8
        };
    }

    private static DecodedInsn DecodePair(uint w)
    {
        var opc = (int)((w >> 30) & 3);
        var isLoad = ((w >> 22) & 1) != 0;
        var mode = (int)((w >> 23) & 3); // 0 no-allocate, 1 post-index, 2 offset, 3 pre-index
        var is64 = opc == 2;
        var scale = is64 ? 8 : 4;
        var disp = Sext((w >> 15) & 0x7F, 7) * scale;
        return new DecodedInsn
        {
            Kind = isLoad ? Arm64Kind.LoadPair : Arm64Kind.StorePair,
            Rd = (int)(w & 31),
            Rt2 = (int)((w >> 10) & 31),
            Rn = (int)((w >> 5) & 31),
            Immediate = disp,
            Is64 = is64,
            WriteBack = mode is 1 or 3
        };
    }
}

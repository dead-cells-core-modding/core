using ELFSharp;
using ELFSharp.ELF;

namespace HashlinkNET.Dehlc;

/// <summary>
/// Recovers Hashlink metadata from an AArch64 HL/C output (libnative-lib.so):
/// type graph, function table, native table and global table. Pure managed code:
/// ELF structure is read through ElfSharp and AArch64 instructions are decoded
/// by a small hand-written decoder, so no native disassembler is required.
/// </summary>
internal static class HlcExtractor
{
    public static HlcMetadata Extract(byte[] data, Action<string>? progress = null)
    {
        using var elf = LoadElf(data);
        return new HlcExtractorSession(data, elf, progress).Run();
    }

    private static ELF<ulong> LoadElf(byte[] data)
    {
        var stream = new MemoryStream(data, writable: false);
        var kind = ELFReader.CheckELFType(stream);
        if (kind == Class.NotELF)
        {
            stream.Dispose();
            throw new InvalidDataException("Not an ELF file.");
        }
        if (kind != Class.Bit64)
        {
            stream.Dispose();
            throw new InvalidDataException("Only 64-bit ELF files are supported.");
        }

        ELF<ulong> elf;
        try
        {
            elf = ELFReader.Load<ulong>(stream, true);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            stream.Dispose();
            throw new InvalidDataException("Not a valid ELF file.", ex);
        }

        try
        {
            if (elf.Endianess != Endianess.LittleEndian)
            {
                throw new InvalidDataException("Only little-endian ELF files are supported.");
            }

            if (elf.Machine != Machine.AArch64)
            {
                throw new InvalidDataException("Only AArch64 ELF files are supported.");
            }

            return elf;
        }
        catch
        {
            elf.Dispose();
            throw;
        }
    }
}

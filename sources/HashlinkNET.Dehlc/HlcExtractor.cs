using LibObjectFile;
using LibObjectFile.Elf;

namespace HashlinkNET.Dehlc;

/// <summary>
/// Recovers Hashlink metadata from an AArch64 HL/C output (libnative-lib.so):
/// type graph, function table, native table and global table. Pure managed code:
/// ELF structure is read through LibObjectFile and AArch64 instructions are decoded
/// by a small hand-written decoder, so no native disassembler is required.
/// </summary>
internal static class HlcExtractor
{
    public static HlcMetadata Extract(byte[] data, Action<string>? progress = null)
    {
        var elf = LoadElf(data);
        return new HlcExtractorSession(data, elf, progress).Run();
    }

    private static ElfFile LoadElf(byte[] data)
    {
        using var stream = new MemoryStream(data, writable: false);
        if (!ElfFile.IsElf(stream))
        {
            throw new InvalidDataException("Not an ELF file.");
        }

        ElfFile elf;
        try
        {
            elf = ElfFile.Read(stream);
        }
        catch (ObjectFileException ex)
        {
            throw new InvalidDataException("Not a valid ELF file.", ex);
        }

        if (elf.FileClass != ElfFileClass.Is64)
        {
            throw new InvalidDataException("Only 64-bit ELF files are supported.");
        }

        if (elf.Encoding != ElfEncoding.Lsb)
        {
            throw new InvalidDataException("Only little-endian ELF files are supported.");
        }

        if (elf.Arch != ElfArchEx.AARCH64)
        {
            throw new InvalidDataException("Only AArch64 ELF files are supported.");
        }

        return elf;
    }
}

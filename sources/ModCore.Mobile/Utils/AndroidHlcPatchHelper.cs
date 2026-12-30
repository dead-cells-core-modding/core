using System.Buffers.Binary;
using LibObjectFile.Elf;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Rewrites an Android HLC game-code ELF so it can be loaded using only Android system libraries.
    /// </summary>
    /// <remarks>
    /// SDL2, OpenAL, EGL and GLES imports are redirected to an in-file zero-return stub. The
    /// resulting file is suitable for metadata processing, but the game cannot render or play
    /// audio with it.
    /// </remarks>
    internal static class AndroidHlcPatchHelper
    {
        private const string StubSymbolName = "get_renderer_name";
        private const uint R_AARCH64_GLOB_DAT = 1025;
        private const uint R_AARCH64_JUMP_SLOT = 1026;
        private const uint MovX0Xzr = 0xAA1F03E0;
        private const uint FmovD0Xzr = 0x9E6703E0;
        private const uint Ret = 0xD65F03C0;
        private const uint Nop = 0xD503201F;

        private static readonly HashSet<string> RemovedLibraries = new(StringComparer.Ordinal)
        {
            "libSDL2.so",
            "libopenal.so",
            "libmain.so",
            "libOpenSLES.so",
            "libEGL.so",
            "libGLESv2.so",
            "libGLESv3.so",
            "libGLESv1_CM.so",
        };

        /// <summary>
        /// Rewrites the supplied HLC game-code ELF in place so it depends only on Android system libraries.
        /// </summary>
        /// <param name="elf">The Android ARM64 HLC game-code ELF to modify.</param>
        public static void PatchSystemOnly(ElfFile elf)
        {
            ArgumentNullException.ThrowIfNull(elf);

            if (elf.FileClass != ElfFileClass.Is64 || elf.Encoding != ElfEncoding.Lsb)
            {
                throw new InvalidDataException("Expected a little-endian ELF64 file.");
            }

            var text = RequireSection<ElfStreamSection>(elf, ".text");
            var bss = RequireSection<ElfNoBitsSection>(elf, ".bss");
            var symbolTable = RequireSection<ElfSymbolTable>(elf, ".dynsym");
            var dynamicTable = RequireSection<ElfDynamicLinkingTable>(elf, ".dynamic");
            var relaPlt = RequireSection<ElfRelocationTable>(elf, ".rela.plt");
            var relaDyn = RequireSection<ElfRelocationTable>(elf, ".rela.dyn");

            var symbols = symbolTable.Entries;
            var removedFunctions = new bool[symbols.Count];
            var removedSymbols = new bool[symbols.Count];
            var stubIndex = -1;
            var stubValue = 0UL;
            var stubSize = 0UL;

            for (var index = 0; index < symbols.Count; index++)
            {
                var symbol = symbols[index];
                var name = symbol.Name.ToString();
                var isDefined = symbol.SectionLink.Section is not null;

                if (isDefined && name == StubSymbolName && stubIndex < 0)
                {
                    stubIndex = index;
                    stubValue = symbol.Value;
                    stubSize = symbol.Size;
                }

                if (isDefined || (!IsRemovedFunction(name) && name != "Android_Window"))
                {
                    continue;
                }

                removedSymbols[index] = true;
                removedFunctions[index] = IsRemovedFunction(name);
            }

            if (stubIndex < 0 || stubSize < 12 || stubSize % 4 != 0
                || stubValue < text.VirtualAddress
                || stubSize > text.Size
                || stubValue - text.VirtualAddress > text.Size - stubSize)
            {
                throw new InvalidDataException($"ELF does not provide a usable {StubSymbolName} stub.");
            }

            if (RetargetPlatformRelocations(relaPlt, removedFunctions, (uint)stubIndex) == 0)
            {
                throw new InvalidDataException("No SDL2/OpenAL PLT relocations were found.");
            }

            WriteStub(text, stubValue, checked((int)stubSize));

            var bssDummy = bss.VirtualAddress + bss.Size;
            if (bssDummy % 8 != 0)
            {
                throw new InvalidDataException("The .bss end is not 8-byte aligned.");
            }

            ExtendBss(elf, bss, bssDummy);

            if (RetargetAndroidWindow(relaDyn, symbols, bssDummy) != 1)
            {
                throw new InvalidDataException("Expected exactly one Android_Window relocation.");
            }

            for (var index = 0; index < symbols.Count; index++)
            {
                if (!removedSymbols[index])
                {
                    continue;
                }

                var symbol = symbols[index];
                if (symbol.Name.ToString() == "Android_Window")
                {
                    symbol.SectionLink = new ElfSectionLink(bss);
                    symbol.Value = bssDummy;
                    symbol.Size = 8;
                }
                else
                {
                    symbol.SectionLink = new ElfSectionLink(text);
                    symbol.Value = stubValue;
                    symbol.Size = 12;
                }

                symbols[index] = symbol;
            }

            RemoveUnusedLibraries(dynamicTable);
        }

        private static int RetargetPlatformRelocations(
            ElfRelocationTable relocationTable,
            bool[] removedFunctions,
            uint stubIndex)
        {
            var relocations = relocationTable.Entries;
            var retargeted = 0;
            for (var index = 0; index < relocations.Count; index++)
            {
                var relocation = relocations[index];
                if (relocation.Type.Value != R_AARCH64_JUMP_SLOT
                    || relocation.SymbolIndex >= removedFunctions.Length
                    || !removedFunctions[relocation.SymbolIndex])
                {
                    continue;
                }

                relocation.SymbolIndex = stubIndex;
                relocations[index] = relocation;
                retargeted++;
            }

            return retargeted;
        }

        private static void WriteStub(ElfStreamSection text, ulong stubValue, int stubSize)
        {
            var stream = text.Stream;
            var originalPosition = stream.Position;
            try
            {
                stream.Position = checked((int)(stubValue - text.VirtualAddress));
                WriteInstruction(stream, MovX0Xzr);
                WriteInstruction(stream, FmovD0Xzr);
                WriteInstruction(stream, Ret);
                for (var offset = 12; offset < stubSize; offset += 4)
                {
                    WriteInstruction(stream, Nop);
                }
            }
            finally
            {
                stream.Position = originalPosition;
            }
        }

        private static void WriteInstruction(Stream stream, uint instruction)
        {
            Span<byte> buffer = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, instruction);
            stream.Write(buffer);
        }

        private static void ExtendBss(ElfFile elf, ElfNoBitsSection bss, ulong bssDummy)
        {
            bss.Size += 8;

            foreach (var segment in elf.Segments)
            {
                if ((ElfSegmentTypeCore)segment.Type.Value != ElfSegmentTypeCore.Load
                    || segment.VirtualAddress > bssDummy
                    || bssDummy > segment.VirtualAddress + segment.SizeInMemory)
                {
                    continue;
                }

                segment.SizeInMemory += 8;
                return;
            }

            throw new InvalidDataException("No PT_LOAD segment covers the end of .bss.");
        }

        private static int RetargetAndroidWindow(
            ElfRelocationTable relocationTable,
            List<ElfSymbol> symbols,
            ulong bssDummy)
        {
            var relocations = relocationTable.Entries;
            var retargeted = 0;
            for (var index = 0; index < relocations.Count; index++)
            {
                var relocation = relocations[index];
                if (relocation.Type.Value != R_AARCH64_GLOB_DAT
                    || relocation.SymbolIndex >= symbols.Count
                    || symbols[(int)relocation.SymbolIndex].Name.ToString() != "Android_Window")
                {
                    continue;
                }

                relocation.Type = ElfRelocationType.R_AARCH64_RELATIVE;
                relocation.SymbolIndex = 0;
                relocation.Addend = checked((long)bssDummy);
                relocations[index] = relocation;
                retargeted++;
            }

            return retargeted;
        }

        private static void RemoveUnusedLibraries(ElfDynamicLinkingTable dynamicTable)
        {
            var entries = dynamicTable.Entries;
            var originalCount = entries.Count;
            var kept = new List<ElfDynamic>(originalCount);

            foreach (var entry in entries)
            {
                if (entry.TagType == ElfDynamicTag.Needed
                    && dynamicTable.TryGetString(entry, out var library)
                    && RemovedLibraries.Contains(library))
                {
                    continue;
                }

                kept.Add(entry);
            }

            while (kept.Count < originalCount)
            {
                kept.Add(new ElfDynamic { Tag = 0, Value = 0 });
            }

            entries.Clear();
            entries.AddRange(kept);
        }

        private static T RequireSection<T>(ElfFile elf, string name) where T : ElfSection
        {
            foreach (var section in elf.Sections)
            {
                if (section.Name.ToString() != name)
                {
                    continue;
                }

                if (section is T typedSection)
                {
                    return typedSection;
                }

                throw new InvalidDataException($"ELF section {name} has unexpected type {section.GetType().Name}.");
            }

            throw new InvalidDataException($"ELF section {name} was not found.");
        }

        private static bool IsRemovedFunction(string name)
        {
            return name.StartsWith("SDL_", StringComparison.Ordinal)
                || (name.StartsWith("al", StringComparison.Ordinal)
                    && name.Length > 2
                    && char.IsUpper(name[2]))
                || name.StartsWith("alc", StringComparison.Ordinal)
                || name.StartsWith("gl", StringComparison.Ordinal)
                || name.StartsWith("egl", StringComparison.Ordinal);
        }
    }
}

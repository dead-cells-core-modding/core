using HashlinkNET.Dehlc;
using LibObjectFile.Elf;
using ModCore.Mobile.Events.Interfaces;
using ModCore.Modules;

namespace ModCore.Mobile.Modules
{
    /// <summary>
    /// Fills the standard symbol and native table information of the mobile game code
    /// before other processing handlers inspect it.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal class GameCodeInfoModule : CoreModule<GameCodeInfoModule>, IOnProcessingGameCode
    {
        public override int Priority => ModulePriorities.GameCodeInfo;

        void IOnProcessingGameCode.OnProcessingGameCode( IOnProcessingGameCode.GameCodeContext context )
        {
            ElfSymbolTable? dynamicSymbols = null;
            foreach (var symbolTable in context.Elf.Sections.OfType<ElfSymbolTable>())
            {
                if (symbolTable.Type != ElfSectionType.DynamicLinkerSymbolTable)
                {
                    continue;
                }

                dynamicSymbols = symbolTable;
                foreach (var symbol in symbolTable.Entries)
                {
                    if (symbol.SectionLink.IsEmpty || symbol.Value == 0)
                    {
                        continue;
                    }

                    var name = symbol.Name.ToString();
                    if (name.Length != 0)
                    {
                        context.Info.SymTable.TryAdd(name, (nint)symbol.Value);
                    }
                }
            }

            var layout = HlcMetadataExtractor.ExtractLayout(
                context.Raw.ToArray(), new() { NormalizeAnonymousEnums = true });
            context.Info.TypeGOTSlots = layout.TypeGOTSlots.Select(value => (nint)value).ToArray();
            context.Info.GlobalGOTSlots = layout.GlobalGOTSlots.Select(value => (nint)value).ToArray();
            context.Info.GlobalAddresses = layout.GlobalAddresses.Select(value => (nint)value).ToArray();
            context.Info.GlobalAbsAddresses = layout.GlobalAbsAddresses.Select(value => (nint)value).ToArray();
            context.Info.GlobalAbsSlots = layout.GlobalAbsSlots.Select(value => (nint)value).ToArray();
            context.Info.FunctionPtrs = layout.FunctionPtrs.Select(value => (nint)value).ToArray();
            context.Info.NativeFunctions = layout.NativeFunctions
                .ToDictionary(native => native.FunctionIndex, native => (nint)native.Address);

            if (dynamicSymbols != null)
            {
                foreach (var section in context.Elf.Sections)
                {
                    if (section.Type != ElfSectionType.RelocationAddends || section is not ElfRelocationTable table)
                    {
                        continue;
                    }

                    foreach (var entry in table.Entries)
                    {
                        if (entry.SymbolIndex == 0 || entry.SymbolIndex >= dynamicSymbols.Entries.Count)
                        {
                            continue;
                        }

                        var name = dynamicSymbols.Entries[(int)entry.SymbolIndex].Name.ToString();
                        if (name.Length != 0)
                        {
                            context.Info.ImportGOTSlots[(long)entry.Offset] = name;
                        }
                    }
                }
            }

            var text = context.Elf.Sections.FirstOrDefault(section => section.Name.ToString() == ".text");
            if (text != null)
            {
                context.Info.TextStart = (nint)text.VirtualAddress;
                context.Info.TextSize = (nint)text.Size;
            }
        }
    }
}

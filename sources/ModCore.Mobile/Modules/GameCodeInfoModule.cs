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
            foreach (var symbolTable in context.Elf.Sections.OfType<ElfSymbolTable>())
            {
                if (symbolTable.Type != ElfSectionType.DynamicLinkerSymbolTable)
                {
                    continue;
                }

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
        }
    }
}

using Hashlink;
using LibObjectFile.Elf;
using ModCore.Mobile.Events.Interfaces;
using ModCore.Modules;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Modules
{
    /// <summary>
    /// Redirects the loaded HL/C game code to DCCM's Hashlink runtime and fills the
    /// metadata module's function table with the game's compiled function pointers.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal unsafe class GameCodeRuntimePatchModule : CoreModule<GameCodeRuntimePatchModule>,
        IOnPatchingRuntimeGameCode
    {
        public override int Priority => ModulePriorities.GameCodeRuntimePatch;

        private readonly List<NativeHooks.HookHandle> detours = [];

        void IOnPatchingRuntimeGameCode.OnPatchingRuntimeGameCode( IOnPatchingRuntimeGameCode.GameCodeContext context )
        {
            var module = HashlinkVM.Instance.Context->m;
            if (module == null)
            {
                throw new InvalidOperationException("The Hashlink module has not been initialized.");
            }

            var code = module->code;
            var functionCount = code->nfunctions + code->nnatives;
            if (context.Info.FunctionPtrs.Length != functionCount)
            {
                throw new InvalidDataException(
                    $"Game code function table has {context.Info.FunctionPtrs.Length} entries, expected {functionCount}.");
            }

            var baseAddress = context.BaseAddress;
            var hookedSources = new HashSet<nint>();

            var backfilled = 0;
            for (var i = 0; i < functionCount; i++)
            {
                if (context.Info.NativeFunctions.ContainsKey(i))
                {
                    continue;
                }

                var relative = context.Info.FunctionPtrs[i];
                if (relative == 0)
                {
                    continue;
                }

                module->functions_ptrs[i] = (void*)unchecked((nint)((ulong)baseAddress + (ulong)relative));
                backfilled++;
            }

            var nativeHooks = 0;
            foreach (var (functionIndex, relative) in context.Info.NativeFunctions)
            {
                if ((uint)functionIndex >= (uint)functionCount || relative == 0)
                {
                    continue;
                }

                var target = (nint)module->functions_ptrs[functionIndex];
                if (target == 0)
                {
                    continue;
                }

                var source = unchecked((nint)((ulong)baseAddress + (ulong)relative));
                if (Hook(source, target, hookedSources))
                {
                    nativeHooks++;
                }
            }

            var libhlHandle = HashlinkVM.Instance.LibhlHandle;
            if (libhlHandle == 0)
            {
                throw new InvalidOperationException("The bundled libhl handle is not available.");
            }

            var hlHooks = 0;
            foreach (var symbolTable in context.Elf.Sections.OfType<ElfSymbolTable>())
            {
                if (symbolTable.Type != ElfSectionType.DynamicLinkerSymbolTable)
                {
                    continue;
                }

                foreach (var symbol in symbolTable.Entries)
                {
                    if (symbol.Type != ElfSymbolType.Function ||
                        symbol.Value == 0 ||
                        symbol.SectionLink.IsEmpty)
                    {
                        continue;
                    }

                    var name = symbol.Name.ToString();
                    if (!name.StartsWith("hl_", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!NativeLibrary.TryGetExport(libhlHandle, name, out var target))
                    {
                        continue;
                    }

                    var source = unchecked((nint)((ulong)baseAddress + symbol.Value));
                    if (Hook(source, target, hookedSources))
                    {
                        hlHooks++;
                    }
                }
            }

            Logger.Information(
                "Runtime game code patched: backfilled {backfilled} function pointers, hooked {nativeHooks} native functions to the module table, hooked {hlHooks} remaining hl functions to libhl",
                backfilled,
                nativeHooks,
                hlHooks);
        }

        private bool Hook( nint source, nint target, HashSet<nint> hookedSources )
        {
            if (source == 0 || target == 0 || source == target)
            {
                return false;
            }

            if (!hookedSources.Add(source))
            {
                return false;
            }

            try
            {
                detours.Add(NativeHooks.Instance.CreateHook(source, target, applyByDefault: true));
                return true;
            }
            catch (Exception ex)
            {
                hookedSources.Remove(source);
                Logger.Warning(ex, "Failed to detour 0x{Source:X} to 0x{Target:X}", source, target);
                return false;
            }
        }
    }
}

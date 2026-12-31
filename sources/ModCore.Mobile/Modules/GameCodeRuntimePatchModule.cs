using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Reflection.Members;
using LibObjectFile.Elf;
using ModCore.Mobile.Events.Interfaces;
using ModCore.Modules;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Modules
{
    /// <summary>
    /// Redirects the loaded HL/C game code to DCCM's Hashlink runtime and fills the
    /// metadata module's function table with the game's compiled function pointers.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal unsafe partial class GameCodeRuntimePatchModule : CoreModule<GameCodeRuntimePatchModule>,
        IOnPatchingRuntimeGameCode
    {
        public override int Priority => ModulePriorities.GameCodeRuntimePatch;

        private readonly List<NativeHooks.HookHandle> detours = [];
        private static nint hlInitTypesOriginal;
        private NativeHooks.HookHandle? hlInitTypesHook;
        private nint gameCodeBase;
        private GameCodeInfo? gameCodeInfo;
        private readonly HashSet<nint> hookedSources = [];
        private readonly List<(nint Source, nint Target)> pendingHlHooks = [];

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
            hookedSources.Clear();
            pendingHlHooks.Clear();
            gameCodeBase = baseAddress;
            gameCodeInfo = context.Info;

            var backfilled = BackfillFunctionPointers(module, baseAddress, context.Info, functionCount);
            var nativeHooks = HookNativeFunctions(module, baseAddress, context.Info, functionCount);

            var libhlHandle = HashlinkVM.Instance.LibhlHandle;
            if (libhlHandle == 0)
            {
                throw new InvalidOperationException("The bundled libhl handle is not available.");
            }

            CollectPendingHlHooks(baseAddress, context.Elf, libhlHandle);
            HookHlInitTypes(baseAddress, context.Info);

            Logger.Information(
                "Runtime game code patched: backfilled {backfilled} function pointers, hooked {nativeHooks} native functions to the module table; {hlHooks} hl function hooks are pending hl_init_types",
                backfilled,
                nativeHooks,
                pendingHlHooks.Count);
        }

        private static int BackfillFunctionPointers( HL_module* module, nint baseAddress, GameCodeInfo info, int functionCount )
        {
            var backfilled = 0;
            for (var i = 0; i < functionCount; i++)
            {
                if (info.NativeFunctions.ContainsKey(i))
                {
                    continue;
                }

                var relative = info.FunctionPtrs[i];
                if (relative == 0)
                {
                    continue;
                }

                module->functions_ptrs[i] = (void*)unchecked((nint)((ulong)baseAddress + (ulong)relative));
                backfilled++;
            }

            return backfilled;
        }

        private int HookNativeFunctions( HL_module* module, nint baseAddress, GameCodeInfo info, int functionCount )
        {
            var nativeHooks = 0;
            foreach (var (functionIndex, relative) in info.NativeFunctions)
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
                if (Hook(source, target))
                {
                    nativeHooks++;
                }
            }

            return nativeHooks;
        }

        private void CollectPendingHlHooks( nint baseAddress, ElfFile elf, nint libhlHandle )
        {
            foreach (var symbolTable in elf.Sections.OfType<ElfSymbolTable>())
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
                    if (hookedSources.Contains(source))
                    {
                        continue;
                    }

                    pendingHlHooks.Add((source, target));
                }
            }
        }

        private (int GotTypes, int CopiedTypes) ApplyTypes( HL_module* module, nint baseAddress, GameCodeInfo info )
        {
            var code = module->code;
            if (info.TypeGOTSlots.Length != code->ntypes)
            {
                throw new InvalidDataException(
                    $"Game code type table has {info.TypeGOTSlots.Length} GOT entries, expected {code->ntypes}.");
            }

            if (info.GlobalGOTSlots.Length != code->nglobals ||
                info.GlobalAddresses.Length != code->nglobals ||
                info.GlobalAbsSlots.Length != info.GlobalAbsAddresses.Length)
            {
                throw new InvalidDataException(
                    $"Game code global table has {info.GlobalAddresses.Length} addresses and {info.GlobalGOTSlots.Length} GOT slots, expected {code->nglobals}.");
            }

            var writable = new WritablePages();
            var preservedGlobals = RedirectGlobals(module, baseAddress, info, writable);
            var (gotTypes, copiedTypes) = RedirectTypes(module, baseAddress, info, writable);

            Logger.Debug("Preserved {preservedGlobals} game-code global values across redirected GOT slots", preservedGlobals);
            return (gotTypes, copiedTypes);
        }

        private (int GotTypes, int CopiedTypes) ApplyStoredTypes()
        {
            var module = HashlinkVM.Instance.Context->m;
            if (module == null || gameCodeInfo == null)
            {
                throw new InvalidOperationException("The runtime game code patch has not been initialized.");
            }

            return ApplyTypes(module, gameCodeBase, gameCodeInfo);
        }

        private void HookHlInitTypes( nint baseAddress, GameCodeInfo info )
        {
            if (!info.SymTable.TryGetValue("hl_init_types", out var relative) || relative == 0)
            {
                Logger.Warning("Game code symbol hl_init_types was not found; type overwrite will only be applied once.");
                return;
            }

            var source = unchecked((nint)((ulong)baseAddress + (ulong)relative));
            hlInitTypesHook = NativeHooks.Instance.CreateHook(
                source,
                (nint)(delegate* unmanaged[Cdecl]<nint, void>)&Hook_hl_init_types,
                applyByDefault: true);
            hlInitTypesOriginal = hlInitTypesHook.Original;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void Hook_hl_init_types( nint argument )
        {
            if (hlInitTypesOriginal == 0)
            {
                return;
            }

            try
            {
                ((delegate* unmanaged[Cdecl]<nint, void>)hlInitTypesOriginal)(argument);
                var (gotTypes, copiedTypes) = Instance.ApplyStoredTypes();
                Instance.PatchEnumComparisons();
                var hlHooks = Instance.InstallPendingHlHooks();
                Logger.Information(
                    "Re-applied game code types after hl_init_types: replaced {gotTypes} type GOT pointers and copied {copiedTypes} type bodies; hooked {hlHooks} hl functions to libhl",
                    gotTypes,
                    copiedTypes,
                    hlHooks);
            }
            catch (Exception ex)
            {
                Logger.Fatal(ex, "Failed to apply game code types after hl_init_types");
                Environment.Exit(-1);
            }
        }

        public nint GetGameCodeSymbol( string name )
        {
            if (gameCodeInfo == null || !gameCodeInfo.SymTable.TryGetValue(name, out var relative) || relative == 0)
            {
                throw new MissingMemberException($"Game code symbol '{name}' was not found.");
            }

            return unchecked((nint)((ulong)gameCodeBase + (ulong)relative));
        }

        public IHashlinkFunc GetGameCodeFunction( string name )
        {
            if (gameCodeInfo == null ||
                !gameCodeInfo.SymTable.TryGetValue(name, out var relative) ||
                relative == 0)
            {
                throw new MissingMemberException($"Game code symbol '{name}' was not found.");
            }

            for (var i = 0; i < gameCodeInfo.FunctionPtrs.Length; i++)
            {
                if (gameCodeInfo.FunctionPtrs[i] == relative)
                {
                    return HashlinkMarshal.Module.GetFunctionByFIndex(i);
                }
            }

            throw new MissingMemberException($"Game code symbol '{name}' is not in the Hashlink function table.");
        }

        private int InstallPendingHlHooks()
        {
            var hooked = 0;
            foreach (var (source, target) in pendingHlHooks)
            {
                if (Hook(source, target))
                {
                    hooked++;
                }
            }

            pendingHlHooks.Clear();
            return hooked;
        }

        private bool Hook( nint source, nint target )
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

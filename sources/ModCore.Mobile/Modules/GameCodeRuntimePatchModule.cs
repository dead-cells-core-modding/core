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
    internal unsafe class GameCodeRuntimePatchModule : CoreModule<GameCodeRuntimePatchModule>,
        IOnPatchingRuntimeGameCode
    {
        private const int ProtReadWrite = 0x1 | 0x2;

        [DllImport("libc", EntryPoint = "mprotect", SetLastError = true)]
        private static extern int MProtect( nint address, nuint length, int protection );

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
                if (Hook(source, target))
                {
                    nativeHooks++;
                }
            }

            var libhlHandle = HashlinkVM.Instance.LibhlHandle;
            if (libhlHandle == 0)
            {
                throw new InvalidOperationException("The bundled libhl handle is not available.");
            }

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
                    if (hookedSources.Contains(source))
                    {
                        continue;
                    }

                    pendingHlHooks.Add((source, target));
                }
            }

            HookHlInitTypes(baseAddress, context.Info);

            Logger.Information(
                "Runtime game code patched: backfilled {backfilled} function pointers, hooked {nativeHooks} native functions to the module table; {hlHooks} hl function hooks are pending hl_init_types",
                backfilled,
                nativeHooks,
                pendingHlHooks.Count);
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

            var gotTypes = 0;
            var copiedTypes = 0;
            var preservedGlobals = 0;
            var writablePages = new HashSet<nint>();
            bool MakeWritable( nint address )
            {
                var page = address & ~(nint)(Environment.SystemPageSize - 1);
                if (writablePages.Contains(page))
                {
                    return true;
                }

                if (MProtect(page, (nuint)Environment.SystemPageSize, ProtReadWrite) != 0)
                {
                    Logger.Warning("Failed to make game code data page 0x{Page:X} writable", page);
                    return false;
                }

                writablePages.Add(page);
                return true;
            }

            var newGlobals = (byte*)module->globals_data;
            for (var i = 0; i < code->nglobals; i++)
            {
                var gotSlot = info.GlobalGOTSlots[i];
                if (gotSlot == 0)
                {
                    continue;
                }

                var gotPtr = (nint*)((nint)((ulong)baseAddress + (ulong)gotSlot));
                var oldPtr = (byte*)((ulong)baseAddress + (ulong)info.GlobalAddresses[i]);
                var newPtr = newGlobals + module->globals_indexes[i];
                if (!MakeWritable((nint)gotPtr))
                {
                    Logger.Warning("Failed to make global GOT slot 0x{Slot:X} writable", (nint)gotPtr);
                    continue;
                }

                var existingValue = *(nint*)oldPtr;
                if (existingValue != 0)
                {
                    *(nint*)newPtr = existingValue;
                    preservedGlobals++;
                }

                *gotPtr = (nint)newPtr;
            }

            for (var i = 0; i < info.GlobalAbsSlots.Length; i++)
            {
                var absoluteSlot = info.GlobalAbsSlots[i];
                var oldGlobal = (byte*)((ulong)baseAddress + (ulong)info.GlobalAbsAddresses[i]);
                var index = -1;
                for (var j = 0; j < code->nglobals; j++)
                {
                    if (info.GlobalAddresses[j] == info.GlobalAbsAddresses[i])
                    {
                        index = j;
                        break;
                    }
                }
                if (index < 0)
                {
                    continue;
                }
                var slotPtr = (nint*)((ulong)baseAddress + (ulong)absoluteSlot);
                if (!MakeWritable((nint)slotPtr))
                {
                    continue;
                }
                var newGlobal = (nint)(newGlobals + module->globals_indexes[index]);
                var oldValue = *(nint*)oldGlobal;
                if (oldValue != 0)
                {
                    *(nint*)(newGlobals + module->globals_indexes[index]) = oldValue;
                    preservedGlobals++;
                }
                *slotPtr = newGlobal;
            }

            for (var i = 0; i < code->ntypes; i++)
            {
                var slot = info.TypeGOTSlots[i];
                var newType = code->types[i];
                if (slot == 0 || newType == null)
                {
                    continue;
                }

                var typeSlot = (HL_type**)unchecked((nint)((ulong)baseAddress + (ulong)slot));
                if (!MakeWritable((nint)typeSlot))
                {
                    continue;
                }

                var oldType = *typeSlot;
                if (oldType != null && oldType != newType && MakeWritable((nint)oldType))
                {
                    // Copy only the original hl_type prefix. The latest HL_type
                    // also has mark_bits after vobj_table, while the game's old
                    // type allocations only reserve the vobj_proto-sized prefix.
                    oldType->kind = newType->kind;
                    oldType->data = newType->data;
                    oldType->vobj_table = newType->vobj_table;
                    HashlinkMarshal.Module.RegisterTypeAlias((nint)oldType, HashlinkMarshal.Module.Types[i]);
                    copiedTypes++;
                }

                *typeSlot = newType;
                gotTypes++;
            }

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

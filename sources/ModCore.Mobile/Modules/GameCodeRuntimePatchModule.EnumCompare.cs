using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Reflection.Members;
using Hashlink.Reflection.Types;
using HashlinkNET.Dehlc;
using MonoMod.Core.Platforms;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Modules
{
    internal unsafe partial class GameCodeRuntimePatchModule
    {
        private const int EnumCompareTrampolineSize = 512;
        private const int EnumCompareFrameSize = 768;

        private bool enumComparisonsPatched;
        private readonly List<IAllocatedMemory> enumCompareTrampolines = [];
        private nint enumCompareTypeArray;

        private enum RegKind
        {
            Unknown,
            Enum,
            Object,
            Array,
            ArrayData,
            TypePtr,
            Page
        }

        private readonly struct RegValue
        {
            public RegKind Kind { get; init; }
            public HashlinkType? Type { get; init; }
            public nint Page { get; init; }

            public static RegValue Unknown => default;
            public static RegValue Enum => new() { Kind = RegKind.Enum };
            public static RegValue Object( HashlinkType type ) => new() { Kind = RegKind.Object, Type = type };
            public static RegValue Array( HashlinkType type ) => new() { Kind = RegKind.Array, Type = type };
            public static RegValue ArrayData( HashlinkType? elementType ) => new() { Kind = RegKind.ArrayData, Type = elementType };
            public static RegValue TypePtr( HashlinkType type ) => new() { Kind = RegKind.TypePtr, Type = type };
            public static RegValue PageValue( nint page ) => new() { Kind = RegKind.Page, Page = page };
        }

        private void PatchEnumComparisons()
        {
            if (enumComparisonsPatched || gameCodeInfo == null || gameCodeBase == 0)
            {
                return;
            }

            var textStart = gameCodeBase + gameCodeInfo.TextStart;
            var textSize = gameCodeInfo.TextSize;
            if (textSize <= 0)
            {
                Logger.Warning("Game code .text section is unavailable; enum comparison patch skipped");
                return;
            }

            var textEnd = textStart + textSize;
            var sites = CollectEnumComparisonSites(textStart, textEnd);

            if (sites.Count == 0)
            {
                enumComparisonsPatched = true;
                Logger.Information("No HLC enum equality comparisons found to patch");
                return;
            }

            var pairs = sites.Select(site => (site.Rn, site.Rm)).Distinct().ToList();
            var pageSize = Environment.SystemPageSize;
            var trampolinesPerPage = Math.Max(1, pageSize / EnumCompareTrampolineSize);
            var pageCount = (pairs.Count + trampolinesPerPage - 1) / trampolinesPerPage;
            var middle = textStart + (textEnd - textStart) / 2;
            var allocations = new List<IAllocatedMemory>(pageCount);
            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                var request = new PositionedAllocationRequest(
                    (IntPtr)middle,
                    (IntPtr)(textStart - 0x7FFF0000),
                    (IntPtr)(textEnd + 0x7FFF0000),
                    new AllocationRequest(pageSize) { Alignment = 16, Executable = true });
                if (!PlatformTriple.Current.System.MemoryAllocator.TryAllocateInRange(request, out var allocation))
                {
                    foreach (var allocated in allocations)
                    {
                        allocated.Dispose();
                    }
                    Logger.Warning("Failed to allocate executable trampolines near HLC code");
                    return;
                }
                allocations.Add(allocation);
            }

            enumCompareTrampolines.AddRange(allocations);
            var pageBuffers = new byte[pageCount][];
            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                pageBuffers[pageIndex] = new byte[pageSize];
            }

            if (!Native.Native.Current.TryLoadLibrary("modcorenative", out var nativeLibrary) ||
                !NativeLibrary.TryGetExport(nativeLibrary, "dccm_compare_enum_or_value", out var helper) ||
                !NativeLibrary.TryGetExport(nativeLibrary, "dccm_compare_enum_or_value_configure", out var configure))
            {
                foreach (var allocated in allocations)
                {
                    allocated.Dispose();
                }
                Logger.Warning("Failed to resolve native enum comparison helper");
                return;
            }

            var enumTypes = HashlinkMarshal.Module.Types
                .Where(type => type.TypeKind == TypeKind.HENUM)
                .Select(type => (nint)type.NativeType)
                .Distinct()
                .OrderBy(type => type)
                .ToArray();
            enumCompareTypeArray = Marshal.AllocHGlobal(enumTypes.Length * sizeof(nint));
            for (var i = 0; i < enumTypes.Length; i++)
            {
                Marshal.WriteIntPtr(enumCompareTypeArray, i * sizeof(nint), enumTypes[i]);
            }
            ((delegate* unmanaged[Cdecl]<nint, int, void>)configure)(enumCompareTypeArray, enumTypes.Length);

            var trampolineByPair = new Dictionary<(int, int), nint>(pairs.Count);
            for (var i = 0; i < pairs.Count; i++)
            {
                var pageIndex = i / trampolinesPerPage;
                var pageOffset = (i % trampolinesPerPage) * EnumCompareTrampolineSize;
                var address = (nint)allocations[pageIndex].BaseAddress + pageOffset;
                fixed (byte* buffer = pageBuffers[pageIndex])
                {
                    EmitTrampoline((uint*)(buffer + pageOffset), pairs[i].Item1, pairs[i].Item2, helper);
                }
                trampolineByPair[pairs[i]] = address;
            }

            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                PlatformTriple.Current.System.PatchData(
                    PatchTargetKind.Executable,
                    allocations[pageIndex].BaseAddress,
                    pageBuffers[pageIndex],
                    Span<byte>.Empty);
            }

            var patched = 0;
            foreach (var group in sites.GroupBy(site => site.Pc & ~(nint)(Environment.SystemPageSize - 1)))
            {
                var page = group.Key;
                var pageBytes = new byte[Environment.SystemPageSize];
                Marshal.Copy((IntPtr)page, pageBytes, 0, pageBytes.Length);
                foreach (var site in group)
                {
                    var trampoline = trampolineByPair[(site.Rn, site.Rm)];
                    var offset = trampoline - site.Pc;
                    if (offset < -0x8000000 || offset > 0x7FFFFFC)
                    {
                        continue;
                    }

                    var word = 0x94000000u | (((uint)(offset >> 2)) & 0x03FFFFFFu);
                    var pageOffset = (int)(site.Pc - page);
                    BinaryPrimitives.WriteUInt32LittleEndian(pageBytes.AsSpan(pageOffset, 4), word);
                    patched++;
                }

                PlatformTriple.Current.System.PatchData(
                    PatchTargetKind.Executable,
                    (IntPtr)page,
                    pageBytes,
                    Span<byte>.Empty);
            }

            enumComparisonsPatched = true;
            Logger.Information(
                "Patched {Sites} HLC enum equality comparisons via {Trampolines} trampolines",
                patched,
                pairs.Count);
        }

        private List<(nint Pc, int Rn, int Rm)> CollectEnumComparisonSites( nint textStart, nint textEnd )
        {
            var sites = new List<(nint Pc, int Rn, int Rm)>();
            var typeByGotSlot = new Dictionary<nint, HashlinkType>();
            for (var i = 0; i < gameCodeInfo!.TypeGOTSlots.Length && i < HashlinkMarshal.Module.Types.Length; i++)
            {
                var slot = gameCodeInfo.TypeGOTSlots[i];
                if (slot != 0)
                {
                    typeByGotSlot[gameCodeBase + slot] = HashlinkMarshal.Module.Types[i];
                }
            }

            var globalBySlot = new Dictionary<nint, HashlinkType>();
            for (var i = 0; i < gameCodeInfo.GlobalGOTSlots.Length && i < HashlinkMarshal.Module.Globals.Length; i++)
            {
                var slot = gameCodeInfo.GlobalGOTSlots[i];
                if (slot != 0)
                {
                    globalBySlot[gameCodeBase + slot] = HashlinkMarshal.Module.Globals[i].Type;
                }
            }
            for (var i = 0; i < gameCodeInfo.GlobalAbsSlots.Length && i < gameCodeInfo.GlobalAbsAddresses.Length; i++)
            {
                var slot = gameCodeInfo.GlobalAbsSlots[i];
                if (slot == 0)
                {
                    continue;
                }

                var address = gameCodeInfo.GlobalAbsAddresses[i];
                var globalIndex = Array.IndexOf(gameCodeInfo.GlobalAddresses, address);
                if (globalIndex >= 0 && globalIndex < HashlinkMarshal.Module.Globals.Length)
                {
                    globalBySlot[gameCodeBase + slot] = HashlinkMarshal.Module.Globals[globalIndex].Type;
                }
            }

            var functionTypes = new Dictionary<nint, HashlinkFuncType>();
            var functionStarts = new List<nint>();
            for (var i = 0; i < gameCodeInfo.FunctionPtrs.Length; i++)
            {
                var relative = gameCodeInfo.FunctionPtrs[i];
                if (relative <= 0 || relative >= gameCodeInfo.TextStart + gameCodeInfo.TextSize)
                {
                    continue;
                }

                var address = gameCodeBase + relative;
                functionStarts.Add(address);
                if (i < HashlinkMarshal.Module.Functions.Length &&
                    HashlinkMarshal.Module.Functions[i] is HashlinkFunction function)
                {
                    functionTypes[address] = function.FuncType;
                }
            }
            functionStarts = functionStarts.Distinct().OrderBy(address => address).ToList();
            if (functionStarts.Count == 0)
            {
                functionStarts.Add(textStart);
            }

            var fieldCache = new Dictionary<HashlinkType, Dictionary<int, HashlinkType>>();
            var arrayElementCache = new Dictionary<HashlinkType, HashlinkType?>();
            var pltSymbolCache = new Dictionary<nint, string?>();
            for (var functionIndex = 0; functionIndex < functionStarts.Count; functionIndex++)
            {
                var functionStart = functionStarts[functionIndex];
                var functionEnd = functionIndex + 1 < functionStarts.Count
                    ? functionStarts[functionIndex + 1]
                    : textEnd;
                var regs = new RegValue[31];
                if (functionTypes.TryGetValue(functionStart, out var functionType))
                {
                    var args = functionType.ArgTypes;
                    for (var argIndex = 0; argIndex < args.Length && argIndex < 8; argIndex++)
                    {
                        regs[argIndex] = FromType(args[argIndex]);
                    }
                }

                var stack = new Dictionary<long, RegValue>();
                long spDelta = 0;
                for (var pc = functionStart; pc + 8 <= functionEnd; pc += 4)
                {
                    var ins = Arm64Decoder.Decode(*(uint*)pc, (ulong)pc);
                    switch (ins.Kind)
                    {
                        case Arm64Kind.Adrp:
                            SetReg(regs, ins.Rd, RegValue.PageValue((nint)ins.Immediate));
                            break;
                        case Arm64Kind.AddImmediate:
                            if (ins.Rd == 31 && ins.Rn == 31)
                            {
                                spDelta += ins.Immediate;
                            }
                            else if (ins.Rd != 31)
                            {
                                var source = GetReg(regs, ins.Rn);
                                SetReg(regs, ins.Rd, source.Kind == RegKind.Page
                                    ? RegValue.PageValue(source.Page + (nint)ins.Immediate)
                                    : source.Kind == RegKind.ArrayData
                                        ? RegValue.ArrayData(source.Type)
                                        : RegValue.Unknown);
                            }
                            break;
                        case Arm64Kind.SubImmediate:
                            if (ins.Rd == 31 && ins.Rn == 31)
                            {
                                spDelta -= ins.Immediate;
                            }
                            else if (ins.Rd != 31)
                            {
                                SetReg(regs, ins.Rd, RegValue.Unknown);
                            }
                            break;
                        case Arm64Kind.AddReg:
                            if (ins.Rd != 31)
                            {
                                var source = GetReg(regs, ins.Rn);
                                SetReg(regs, ins.Rd, source.Kind is RegKind.Array or RegKind.ArrayData
                                    ? RegValue.ArrayData(GetArrayElementType(source, arrayElementCache))
                                    : RegValue.Unknown);
                            }
                            break;
                        case Arm64Kind.MovReg:
                            if (ins.Rd != 31)
                            {
                                SetReg(regs, ins.Rd, GetReg(regs, ins.Rn));
                            }
                            break;
                        case Arm64Kind.Load:
                            if (ins.Rd != 31)
                            {
                                if (ins.Rn == 31)
                                {
                                    SetReg(regs, ins.Rd, stack.GetValueOrDefault(spDelta + ins.Immediate));
                                }
                                else
                                {
                                    SetReg(regs, ins.Rd, LoadValue(GetReg(regs, ins.Rn), ins, typeByGotSlot,
                                        globalBySlot, fieldCache, arrayElementCache));
                                }
                            }
                            break;
                        case Arm64Kind.Store:
                            if (ins.Rn == 31)
                            {
                                stack[spDelta + ins.Immediate] = GetReg(regs, ins.Rd);
                            }
                            break;
                        case Arm64Kind.LoadPair:
                            if (ins.Rn == 31)
                            {
                                var baseOffset = GetPairBaseOffset(ref spDelta, ins);
                                SetReg(regs, ins.Rd, stack.GetValueOrDefault(baseOffset));
                                SetReg(regs, ins.Rt2, stack.GetValueOrDefault(baseOffset + 8));
                            }
                            else
                            {
                                SetReg(regs, ins.Rd, RegValue.Unknown);
                                SetReg(regs, ins.Rt2, RegValue.Unknown);
                            }
                            break;
                        case Arm64Kind.StorePair:
                            if (ins.Rn == 31)
                            {
                                var baseOffset = GetPairBaseOffset(ref spDelta, ins);
                                stack[baseOffset] = GetReg(regs, ins.Rd);
                                stack[baseOffset + 8] = GetReg(regs, ins.Rt2);
                            }
                            break;
                        case Arm64Kind.Bl:
                        {
                            var target = (nint)ins.Immediate;
                            var returnValue = RegValue.Unknown;
                            if (functionTypes.TryGetValue(target, out var calledType))
                            {
                                returnValue = FromType(calledType.ReturnType);
                            }
                            else
                            {
                                var symbol = ResolvePltSymbol(target, pltSymbolCache);
                                returnValue = symbol switch
                                {
                                    "hl_dyn_castp" when GetReg(regs, 2).Kind == RegKind.TypePtr && GetReg(regs, 2).Type != null
                                        => FromType(GetReg(regs, 2).Type),
                                    "hl_alloc_enum" when GetReg(regs, 0).Kind == RegKind.TypePtr && GetReg(regs, 0).Type != null
                                        => FromType(GetReg(regs, 0).Type),
                                    "hl_alloc_obj" when GetReg(regs, 0).Kind == RegKind.TypePtr && GetReg(regs, 0).Type != null
                                        => RegValue.Object(GetReg(regs, 0).Type!),
                                    "hl_alloc_array" when GetReg(regs, 0).Kind == RegKind.TypePtr && GetReg(regs, 0).Type != null
                                        => RegValue.Array(GetReg(regs, 0).Type!),
                                    _ => RegValue.Unknown
                                };
                            }
                            ApplyCall(regs, returnValue);
                            break;
                        }
                        case Arm64Kind.Blr:
                            ApplyCall(regs, RegValue.Unknown);
                            break;
                        case Arm64Kind.B:
                            break;
                        case Arm64Kind.Ret:
                            break;
                        case Arm64Kind.Br:
                            Array.Clear(regs);
                            break;
                        case Arm64Kind.WriteRd:
                            if (ins.Rd != 31)
                            {
                                SetReg(regs, ins.Rd, RegValue.Unknown);
                            }
                            break;
                        case Arm64Kind.CmpReg:
                        {
                            if (ins.Rn == 31 || ins.Rt2 == 31 || ins.Rn == ins.Rt2)
                            {
                                break;
                            }

                            if (GetReg(regs, ins.Rn).Kind != RegKind.Enum &&
                                GetReg(regs, ins.Rt2).Kind != RegKind.Enum)
                            {
                                break;
                            }

                            var next = *(uint*)(pc + 4);
                            var isBranch = (next & 0xFF000010u) == 0x54000000u && (next & 0xFu) <= 1u;
                            var isCset = (next & 0xFFFF0FE0u) == 0x1A9F07E0u && ((next >> 12) & 0xFu) <= 1u;
                            if (isBranch || isCset)
                            {
                                sites.Add((pc, ins.Rn, ins.Rt2));
                            }
                            break;
                        }
                    }
                }
            }

            return sites;
        }

        private static RegValue FromType( HashlinkType? type )
        {
            return type?.TypeKind switch
            {
                TypeKind.HENUM => RegValue.Enum,
                TypeKind.HOBJ => RegValue.Object(type),
                TypeKind.HARRAY => RegValue.Array(type),
                _ => RegValue.Unknown
            };
        }

        private static RegValue GetReg( RegValue[] regs, int index )
        {
            return index >= 0 && index < 31 ? regs[index] : RegValue.Unknown;
        }

        private static void SetReg( RegValue[] regs, int index, RegValue value )
        {
            if (index >= 0 && index < 31)
            {
                regs[index] = value;
            }
        }

        private static RegValue LoadValue( RegValue source, DecodedInsn ins,
            Dictionary<nint, HashlinkType> typeByGotSlot,
            Dictionary<nint, HashlinkType> globalBySlot,
            Dictionary<HashlinkType, Dictionary<int, HashlinkType>> fieldCache,
            Dictionary<HashlinkType, HashlinkType?> arrayElementCache )
        {
            if (source.Kind == RegKind.Page)
            {
                var address = source.Page + (nint)ins.Immediate;
                if (typeByGotSlot.TryGetValue(address, out var type))
                {
                    return RegValue.TypePtr(type);
                }
                if (globalBySlot.TryGetValue(address, out var globalType))
                {
                    return FromType(globalType);
                }
                return RegValue.Unknown;
            }

            if (source.Kind == RegKind.Object && source.Type is HashlinkObjectType objectType)
            {
                if (!fieldCache.TryGetValue(objectType, out var fields))
                {
                    fields = new Dictionary<int, HashlinkType>();
                    var runtime = objectType.TypeData->rt;
                    if (runtime != null)
                    {
                        foreach (var field in objectType.Fields)
                        {
                            fields[runtime->fields_indexes[field.Index]] = field.FieldType;
                        }
                    }
                    fieldCache[objectType] = fields;
                }
                return fields.TryGetValue((int)ins.Immediate, out var fieldType)
                    ? FromType(fieldType)
                    : RegValue.Unknown;
            }

            if (source.Kind == RegKind.Array && ins.Immediate == 0x18)
            {
                return FromType(GetArrayElementType(source, arrayElementCache));
            }

            if (source.Kind == RegKind.ArrayData && ins.Immediate == 0x18)
            {
                return FromType(source.Type);
            }

            return RegValue.Unknown;
        }

        private static HashlinkType? GetArrayElementType( RegValue source,
            Dictionary<HashlinkType, HashlinkType?> cache )
        {
            if (source.Type == null)
            {
                return null;
            }
            if (cache.TryGetValue(source.Type, out var cached))
            {
                return cached;
            }
            HashlinkType? elementType = null;
            if (source.Type is HashlinkArrayType arrayType && arrayType.TypeData->at != null)
            {
                elementType = HashlinkMarshal.Module.GetMemberFrom<HashlinkType>(arrayType.TypeData->at);
            }
            cache[source.Type] = elementType;
            return elementType;
        }

        private static long GetPairBaseOffset( ref long spDelta, DecodedInsn ins )
        {
            var displacement = ins.Immediate;
            if (!ins.WriteBack)
            {
                return spDelta + displacement;
            }
            if (displacement < 0)
            {
                spDelta += displacement;
                return spDelta;
            }
            var baseOffset = spDelta;
            spDelta += displacement;
            return baseOffset;
        }

        private static void ApplyCall( RegValue[] regs, RegValue returnValue )
        {
            for (var i = 0; i <= 18; i++)
            {
                regs[i] = RegValue.Unknown;
            }
            regs[30] = RegValue.Unknown;
            regs[0] = returnValue;
        }

        private string? ResolvePltSymbol( nint target, Dictionary<nint, string?> cache )
        {
            if (cache.TryGetValue(target, out var cached))
            {
                return cached;
            }

            string? symbol = null;
            var adrp = Arm64Decoder.Decode(*(uint*)target, (ulong)target);
            var load = Arm64Decoder.Decode(*(uint*)(target + 4), (ulong)(target + 4));
            var add = Arm64Decoder.Decode(*(uint*)(target + 8), (ulong)(target + 8));
            if (adrp.Kind == Arm64Kind.Adrp && load.Kind == Arm64Kind.Load)
            {
                var slot = adrp.Immediate + load.Immediate;
                if (add.Kind == Arm64Kind.AddImmediate)
                {
                    slot += add.Immediate;
                }
                if (gameCodeInfo!.ImportGOTSlots.TryGetValue(slot - (long)gameCodeBase, out var name))
                {
                    symbol = name;
                }
            }
            cache[target] = symbol;
            return symbol;
        }

        private static void EmitTrampoline( uint* dst, int rn, int rm, nint helper )
        {
            // The generated trampoline is equivalent to:
            //
            //   sub sp, sp, #768
            //   stp x0, x1, [sp, #0]
            //   stp x2, x3, [sp, #16]
            //   ...
            //   stp x16, x17, [sp, #128]
            //   str x18, [sp, #144]
            //   str x30, [sp, #152]
            //   stp x19, x20, [sp, #160]
            //   stp x21, x22, [sp, #176]
            //   stp x23, x24, [sp, #192]
            //   stp x25, x26, [sp, #208]
            //   stp x27, x28, [sp, #224]
            //   str x29, [sp, #240]
            //   stp q0, q1, [sp, #256]
            //   ...
            //   stp q30, q31, [sp, #736]
            //   ldr x0, [sp, #(rn * 8)]        // or the saved slot for x19-x30
            //   ldr x1, [sp, #(rm * 8)]        // or the saved slot for x19-x30
            //   movz x16, #helper[15:0]
            //   movk x16, #helper[31:16], lsl #16
            //   movk x16, #helper[47:32], lsl #32
            //   movk x16, #helper[63:48], lsl #48
            //   blr x16
            //   cmp w0, #0
            //   ldp q30, q31, [sp, #736]
            //   ...
            //   ldp q0, q1, [sp, #256]
            //   ldr x29, [sp, #240]
            //   ldp x27, x28, [sp, #224]
            //   ...
            //   ldp x19, x20, [sp, #160]
            //   ldr x18, [sp, #144]
            //   ldr x30, [sp, #152]
            //   ldp x16, x17, [sp, #128]
            //   ...
            //   ldp x0, x1, [sp, #0]
            //   add sp, sp, #768
            //   ret
            //
            // The helper is a C function, so caller-saved GPRs and SIMD registers
            // must be preserved across the call. The original cmp only changed flags.
            var code = new List<uint>(64);
            void Emit( uint word ) => code.Add(word);

            // sub sp, sp, #768
            Emit(0xD1000000u | ((uint)EnumCompareFrameSize << 10) | (31u << 5) | 31u);
            // stp x0, x1, [sp, #0] ... stp x16, x17, [sp, #128]
            for (var r = 0; r < 18; r += 2)
            {
                Emit(0xA9000000u | (((uint)r & 0x7Fu) << 15) | ((uint)(r + 1) << 10) | (31u << 5) | (uint)r);
            }
            // str x18, [sp, #144]
            Emit(0xF9000000u | ((144u / 8u) << 10) | (31u << 5) | 18u);
            // str x30, [sp, #152]
            Emit(0xF9000000u | ((152u / 8u) << 10) | (31u << 5) | 30u);
            // stp x19, x20, [sp, #160] ... stp x27, x28, [sp, #224]
            for (var r = 19; r < 29; r += 2)
            {
                var offset = 160u + (uint)(r - 19) * 8u;
                Emit(0xA9000000u | ((offset / 8u) << 15) | ((uint)(r + 1) << 10) | (31u << 5) | (uint)r);
            }
            // str x29, [sp, #240]
            Emit(0xF9000000u | ((240u / 8u) << 10) | (31u << 5) | 29u);
            // stp q0, q1, [sp, #256] ... stp q30, q31, [sp, #736]
            for (var pair = 0; pair < 16; pair++)
            {
                var offset = 256u + (uint)pair * 32u;
                Emit(0xAD000000u | ((offset / 16u) << 15) | ((uint)(pair * 2 + 1) << 10) | (31u << 5) | (uint)(pair * 2));
            }

            // ldr x0, [sp, #(rn * 8)] / mov x0, xrn
            EmitLoadOperand(code, 0, rn);
            // ldr x1, [sp, #(rm * 8)] / mov x1, xrm
            EmitLoadOperand(code, 1, rm);

            // movz x16, #helper[15:0]
            Emit(0xD2800000u | (((uint)helper & 0xFFFFu) << 5) | 16u);
            // movk x16, #helper[31:16], lsl #16
            Emit(0xF2800000u | (((uint)(helper >> 16) & 0xFFFFu) << 5) | (1u << 21) | 16u);
            // movk x16, #helper[47:32], lsl #32
            Emit(0xF2800000u | (((uint)(helper >> 32) & 0xFFFFu) << 5) | (2u << 21) | 16u);
            // movk x16, #helper[63:48], lsl #48
            Emit(0xF2800000u | (((uint)(helper >> 48) & 0xFFFFu) << 5) | (3u << 21) | 16u);
            // blr x16
            Emit(0xD63F0000u | (16u << 5));
            // cmp w0, #0
            Emit(0x7100001Fu);

            // ldp q30, q31, [sp, #736] ... ldp q0, q1, [sp, #256]
            for (var pair = 15; pair >= 0; pair--)
            {
                var offset = 256u + (uint)pair * 32u;
                Emit(0xAD400000u | ((offset / 16u) << 15) | ((uint)(pair * 2 + 1) << 10) | (31u << 5) | (uint)(pair * 2));
            }
            // ldr x29, [sp, #240]
            Emit(0xF9400000u | ((240u / 8u) << 10) | (31u << 5) | 29u);
            // ldp x27, x28, [sp, #224] ... ldp x19, x20, [sp, #160]
            for (var r = 27; r >= 19; r -= 2)
            {
                var offset = 160u + (uint)(r - 19) * 8u;
                Emit(0xA9400000u | ((offset / 8u) << 15) | ((uint)(r + 1) << 10) | (31u << 5) | (uint)r);
            }
            // ldr x18, [sp, #144]
            Emit(0xF9400000u | ((144u / 8u) << 10) | (31u << 5) | 18u);
            // ldr x30, [sp, #152]
            Emit(0xF9400000u | ((152u / 8u) << 10) | (31u << 5) | 30u);
            // ldp x16, x17, [sp, #128] ... ldp x0, x1, [sp, #0]
            for (var r = 16; r >= 0; r -= 2)
            {
                Emit(0xA9400000u | (((uint)r & 0x7Fu) << 15) | ((uint)(r + 1) << 10) | (31u << 5) | (uint)r);
            }
            // add sp, sp, #768
            Emit(0x91000000u | ((uint)EnumCompareFrameSize << 10) | (31u << 5) | 31u);
            // ret
            Emit(0xD65F03C0u);

            for (var i = 0; i < code.Count; i++)
            {
                dst[i] = code[i];
            }
        }

        private static void EmitLoadOperand( List<uint> code, int dst, int src )
        {
            if (src <= 18)
            {
                // ldr x(dst), [sp, #(src * 8)]
                code.Add(0xF9400000u | (((uint)src * 8u / 8u) << 10) | (31u << 5) | (uint)dst);
            }
            else if (src >= 19 && src <= 28)
            {
                // ldr x(dst), [sp, #(160 + (src - 19) * 8)]
                var offset = 160u + (uint)(src - 19) * 8u;
                code.Add(0xF9400000u | ((offset / 8u) << 10) | (31u << 5) | (uint)dst);
            }
            else if (src == 29)
            {
                // ldr x(dst), [sp, #240]
                code.Add(0xF9400000u | ((240u / 8u) << 10) | (31u << 5) | (uint)dst);
            }
            else if (src == 30)
            {
                // ldr x(dst), [sp, #152]
                code.Add(0xF9400000u | ((152u / 8u) << 10) | (31u << 5) | (uint)dst);
            }
            else
            {
                // mov x(dst), xzr (SP is not a valid cmp operand)
                code.Add(0xAA0003E0u | (31u << 16) | (uint)dst);
            }
        }
    }
}
